using Faro.Billing.Contracts;
using Faro.Billing.Domain;
using Faro.Billing.Service.Data;
using Faro.Messaging;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using PactNet;
using PactNet.Matchers;
using PactNet.Verifier;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// Consumer-driven contract (step 20, UC-161, NFR-81) between Faro.Api (consumer, <c>BillingClient</c>) and Faro.Billing.Service (provider): the consumer test writes
/// <c>pacts/Faro.Api-Faro.Billing.Service.json</c>; the provider test replays it against the real service over HTTP and a real database.
/// Contrato dirigido por el consumidor (paso 20, UC-161, NFR-81) entre Faro.Api (consumidor, <c>BillingClient</c>) y Faro.Billing.Service (proveedor): la prueba del
/// consumidor escribe el pact; la del proveedor lo reproduce contra el servicio real por HTTP y una base real.
/// </summary>
[Collection("billing-contract")]
public sealed class BillingContractTests
{
    private const string Consumer = "Faro.Api";
    private const string Provider = "Faro.Billing.Service";
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid BookingWithInvoice = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid BookingWithout = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static string PactDir => Path.Combine(Path.GetDirectoryName(SourceFile())!, "pacts");

    private static string SourceFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path; // pacts live next to the source, whatever the output folder / los pacts viven junto al código

    private static string InvoicePath(Guid booking) => $"/api/v1/tenants/{Tenant}/invoices/by-booking/{booking}";

    [Fact]
    public async Task Consumer_reads_an_invoice_and_a_missing_one()
    {
        var pact = Pact.V4(Consumer, Provider, new PactConfig { PactDir = PactDir }).WithHttpInteractions();

        pact.UponReceiving("a request for the invoice of a booking")
            .Given("a draft invoice exists for the booking")
            .WithRequest(HttpMethod.Get, InvoicePath(BookingWithInvoice))
            .WithHeader(ServiceAuthOptions.HeaderName, Match.Type(ApiFactory.ServiceKeyForTests))
            .WillRespond()
            .WithStatus(System.Net.HttpStatusCode.OK)
            .WithJsonBody(new
            {
                id = Match.Type(Guid.NewGuid()),
                bookingId = BookingWithInvoice,
                // number and issuedAt are null until issued, so the consumer does not pin them. / number e issuedAt son null hasta emitir: el consumidor no los fija.
                status = Match.Regex("Draft", "^(Draft|Issued|Paid|Void)"),
                net = Match.Decimal(100m),
                vat = Match.Decimal(21m),
                total = Match.Decimal(121m),
                currency = Match.Regex("Ars", "^[A-Za-z]{3}$"),
                createdAt = Match.Type(DateTimeOffset.UtcNow),
            });

        pact.UponReceiving("a request for the invoice of a booking that has none")
            .Given("no invoice exists for the booking")
            .WithRequest(HttpMethod.Get, InvoicePath(BookingWithout))
            .WithHeader(ServiceAuthOptions.HeaderName, Match.Type(ApiFactory.ServiceKeyForTests))
            .WillRespond()
            .WithStatus(System.Net.HttpStatusCode.NotFound);

        await pact.VerifyAsync(async ctx =>
        {
            using var http = new HttpClient { BaseAddress = ctx.MockServerUri };
            http.DefaultRequestHeaders.Add(ServiceAuthOptions.HeaderName, ApiFactory.ServiceKeyForTests);
            var client = new Faro.Api.Infrastructure.BillingClient(http);

            var invoice = await client.GetInvoiceAsync(Tenant, BookingWithInvoice, CancellationToken.None);
            invoice.ShouldNotBeNull();
            invoice.BookingId.ShouldBe(BookingWithInvoice);
            invoice.Total.ShouldBe(121m);

            (await client.GetInvoiceAsync(Tenant, BookingWithout, CancellationToken.None)).ShouldBeNull();
        });
    }

    [Fact]
    public async Task Provider_honours_the_pact_written_by_the_consumer()
    {
        await Consumer_reads_an_invoice_and_a_missing_one(); // always verify a fresh pact (tests in a class may run in any order) / siempre verificar un pact fresco
        var pactFile = new FileInfo(Path.Combine(PactDir, $"{Consumer}-{Provider}.json"));
        pactFile.Exists.ShouldBeTrue("run the consumer test first (it writes the pact) / correr antes la prueba del consumidor");

        var database = "FaroBillingPact_" + Guid.NewGuid().ToString("N");
        var connection = $"{TestInfra.SqlServer};Database={database}";
        await using var app = Faro.Billing.Service.BillingApp.Create(
        [
            $"--ConnectionStrings:Billing={connection}",
            $"--ServiceAuth:Key={ApiFactory.ServiceKeyForTests}",
            "--Messaging:Transport=InMemory",
            "--Logging:LogLevel:Default=Error",
            "--urls=http://127.0.0.1:0",
        ]);
        try
        {
            await Faro.Billing.Service.BillingApp.PrepareDatabaseAsync(app.Services, CancellationToken.None);
            await SeedAsync(app.Services);
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

            using var verifier = new PactVerifier(Provider, new PactVerifierConfig());
            verifier.WithHttpEndpoint(new Uri(address)).WithFileSource(pactFile).Verify();
        }
        finally
        {
            await app.StopAsync();
            SqlConnection.ClearAllPools();
            using var master = new SqlConnection(TestInfra.SqlServer);
            await master.OpenAsync();
            using var cmd = master.CreateCommand();
#pragma warning disable CA2100 // The name is a GUID we generated. / El nombre es un GUID generado por nosotros.
            cmd.CommandText = $"IF DB_ID('{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END";
#pragma warning restore CA2100
            await cmd.ExecuteNonQueryAsync();
        }
    }

    // The one provider state with data ("a draft invoice exists") is seeded before the service starts; "no invoice exists" needs nothing. / El único estado con datos se siembra antes de arrancar.
    private static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        db.UseTenant(Tenant);
        db.Invoices.Add(Invoice.Draft(new Faro.SharedKernel.TenantId(Tenant), BookingWithInvoice, Guid.NewGuid(), 100m, 21m, 121m, Faro.SharedKernel.Currency.Ars, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }
}
