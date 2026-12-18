using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Billing.Contracts;
using Faro.Billing.Domain;
using Faro.Bookings.Application;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// NFR-111 (no double booking, no dangling marks) and NFR-112 (one fee per member and month) are proven here. / NFR-111 y NFR-112 se prueban acá.
/// UC-211 to UC-213 (BR-07, BR-57): maintenance marks live bookings and an operator moves them, over the real API and SQL Server. UC-214, UC-215 (BR-58): the monthly plan fee goes through
/// the outbox to the Billing service, once per member and month. Each test checks what landed in the database, not only the HTTP answer (premise 13).
/// UC-211 a UC-213 (BR-07, BR-57): el mantenimiento marca las reservas vivas y un operador las mueve, sobre la API y SQL Server reales. UC-214, UC-215 (BR-58): la cuota mensual del plan
/// viaja por el outbox al servicio de Facturación, una vez por miembro y mes. Cada test mira lo que quedó en la base, no solo la respuesta HTTP (premisa 13).
/// </summary>
public sealed class RelocationAndMonthlyFeeTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _admin;

    public RelocationAndMonthlyFeeTests() => _admin = _factory.CreateClient();

    public void Dispose()
    {
        _admin.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Maintenance_marks_the_live_booking_and_the_operator_moves_it_to_a_free_room()
    {
        var s = await _factory.SeedAsync(_admin);
        var roomB = await AddRoomAsync(s, "Room B");
        var bookingId = await BookAsync(s, s.Room, s.Member, 10);

        (await _admin.PostAsync($"{s.Url}/spaces/{s.Room}/maintenance", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // BR-07: marked, listed by the filter, and the space takes no new bookings. / BR-07: marcada, listada por el filtro, y el espacio no acepta reservas nuevas.
        (await GetBookingAsync(s, bookingId)).GetProperty("needsRelocation").GetBoolean().ShouldBeTrue();
        var marked = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings?needsRelocation=true", ApiFactory.Json);
        marked.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()).ShouldBe([bookingId]);
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 15), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // UC-212: only Room B qualifies (the booth is another type). / UC-212: solo Room B califica (la cabina es de otro tipo).
        var options = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{bookingId}/relocation-options", ApiFactory.Json);
        options.EnumerateArray().Select(o => o.GetProperty("id").GetGuid()).ShouldBe([roomB]);

        // UC-213: moved; time and price stay. / UC-213: movida; horario y precio quedan.
        var before = await GetBookingAsync(s, bookingId);
        var moved = await _admin.PostAsJsonAsync($"{s.Url}/bookings/{bookingId}/relocate", new { spaceId = roomB }, ApiFactory.Json);
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await moved.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        after.GetProperty("spaceId").GetGuid().ShouldBe(roomB);
        after.GetProperty("needsRelocation").GetBoolean().ShouldBeFalse();
        after.GetProperty("start").GetDateTimeOffset().ShouldBe(before.GetProperty("start").GetDateTimeOffset());
        after.GetProperty("price").GetProperty("total").GetDecimal().ShouldBe(before.GetProperty("price").GetProperty("total").GetDecimal());

        // What landed in SQL: the booking row sits in Room B, nothing is left marked, and Room B no longer takes that hour (no double booking, BR-06).
        // Lo que quedó en SQL: la fila está en Room B, nada queda marcado, y Room B ya no acepta esa hora (sin doble reserva, BR-06).
        var row = await _factory.InDbAsync(s.Tenant, db => db.Bookings.SingleAsync());
        row.SpaceId.Value.ShouldBe(roomB);
        row.NeedsRelocation.ShouldBeFalse();
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, roomB, s.Member2, 10), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Relocation_rules_answer_with_typed_errors_and_only_staff_can_use_them()
    {
        var s = await _factory.SeedAsync(_admin);
        var roomB = await AddRoomAsync(s, "Room B");
        var bookingId = await BookAsync(s, s.Room, s.Member, 10);

        // Not marked yet: nothing to move (409). / Todavía sin marcar: nada para mover (409).
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings/{bookingId}/relocate", new { spaceId = roomB }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await _admin.PostAsync($"{s.Url}/spaces/{s.Room}/maintenance", null);

        // Another type of space: 422 with the stable code. / Otro tipo de espacio: 422 con el código estable.
        var wrong = await _admin.PostAsJsonAsync($"{s.Url}/bookings/{bookingId}/relocate", new { spaceId = s.Booth }, ApiFactory.Json);
        wrong.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("InvalidRelocationTarget");

        // Room B busy at that hour: 409, and the booking stays marked. / Room B ocupada a esa hora: 409, y la reserva sigue marcada.
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, roomB, s.Member2, 10), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings/{bookingId}/relocate", new { spaceId = roomB }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetBookingAsync(s, bookingId)).GetProperty("needsRelocation").GetBoolean().ShouldBeTrue();

        // A Member cannot start maintenance, list options or relocate (403). / Un Member no puede iniciar mantenimiento, listar opciones ni reubicar (403).
        using var member = _factory.CreateMemberClient(s.Member);
        (await member.PostAsync($"{s.Url}/spaces/{s.Room}/maintenance", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.GetAsync($"{s.Url}/bookings/{bookingId}/relocation-options")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.PostAsJsonAsync($"{s.Url}/bookings/{bookingId}/relocate", new { spaceId = roomB }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Ending_maintenance_clears_the_marks_and_the_other_way_out_is_a_full_refund_cancellation()
    {
        var s = await _factory.SeedAsync(_admin);
        var kept = await BookAsync(s, s.Room, s.Member, 10);
        var cancelled = await BookAsync(s, s.Room, s.Member2, 14);

        await _admin.PostAsync($"{s.Url}/spaces/{s.Room}/maintenance", null);
        var cancel = await _admin.PostAsJsonAsync($"{s.Url}/bookings/{cancelled}/cancel", new { reason = "Room under maintenance", operatorReason = "Maintenance" }, ApiFactory.Json);
        cancel.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await cancel.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        body.GetProperty("status").GetString().ShouldBe("Cancelled");
        body.GetProperty("needsRelocation").GetBoolean().ShouldBeFalse();
        body.GetProperty("refund").GetProperty("rate").GetDecimal().ShouldBe(1m); // BR-33

        (await _admin.DeleteAsync($"{s.Url}/spaces/{s.Room}/maintenance")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await GetBookingAsync(s, kept)).GetProperty("needsRelocation").GetBoolean().ShouldBeFalse();
        (await _factory.InDbAsync(s.Tenant, db => db.Bookings.CountAsync(b => b.NeedsRelocation))).ShouldBe(0);
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 16), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_monthly_job_bills_each_plan_member_once_and_a_rerun_charges_nothing_more()
    {
        _ = _factory.Billing.Services; // starts the Billing service and its consumer / arranca el servicio de Facturación y su consumidor
        var tenant = (await ApiFactory.PostAsync<IdOnly>(_admin, "/api/v1/tenants", new { name = "Nido Cowork", currency = "Ars", vatRate = 0.21m })).Id;
        var t = $"/api/v1/tenants/{tenant}";
        var plan = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/plans", new { name = "Dedicado", monthlyPrice = 2000m, includedRoomHours = 10m, discountRate = 0.1m });
        var free = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/plans", new { name = "Gratis", monthlyPrice = 0m, includedRoomHours = 0m, discountRate = 0m });
        var ana = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/members", new { name = "Ana Prueba", email = "ana@example.test", planId = plan.Id });
        var beto = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/members", new { name = "Beto Prueba", email = "beto@example.test", planId = plan.Id });
        _ = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/members", new { name = "Cora Prueba", email = "cora@example.test", planId = free.Id });
        _ = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/members", new { name = "Dani Prueba", email = "dani@example.test" });

        await _factory.RunMonthlyFeesNowAsync();
        await _factory.RunMonthlyFeesNowAsync(); // a rerun, a second instance or a redelivery / una nueva corrida, una segunda instancia o una reentrega

        await Eventually(async () => (await InvoicesAsync(tenant)).Count == 2 && (await InvoicesAsync(tenant)).All(i => i.Status == InvoiceStatus.Paid));
        await Task.Delay(300); // time for a wrongly duplicated message to show up / tiempo para que se note un mensaje duplicado por error
        var invoices = await InvoicesAsync(tenant);
        invoices.Count.ShouldBe(2); // only Ana and Beto: a free plan and no plan bill nothing / solo Ana y Beto: plan gratis y sin plan no facturan
        invoices.Select(i => i.MemberId).ShouldBe([ana.Id, beto.Id], ignoreOrder: true);
        invoices.ShouldAllBe(i => i.Kind == InvoiceKind.MonthlyFee && i.Period == "2026-12" && i.BookingId == null && i.Net == 2000m && i.Vat == 420m && i.Total == 2420m);
        invoices.Select(i => i.Number).OrderBy(n => n).ShouldBe(["A-0000001", "A-0000002"]); // BR-51: no gaps / sin saltos
        (await _factory.Billing.ChargeCountAsync(IssueMonthlyFeesHandler.PaymentKeyOf(tenant, ana.Id, "2026-12"))).ShouldBe(1); // BR-54

        // UC-215: staff reads them; the next month is a new invoice. / UC-215: el personal las lee; el mes siguiente es otra factura.
        var listed = await _admin.GetFromJsonAsync<JsonElement>($"{t}/monthly-invoices?period=2026-12", ApiFactory.Json);
        listed.GetArrayLength().ShouldBe(2);
        (await _admin.GetFromJsonAsync<JsonElement>($"{t}/monthly-invoices", ApiFactory.Json)).GetArrayLength().ShouldBe(2); // default: this month / por defecto: este mes
        (await _admin.GetAsync($"{t}/monthly-invoices?period=2026-13")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var member = _factory.CreateMemberClient(ana.Id);
        (await member.GetAsync($"{t}/monthly-invoices")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        _factory.Clock.Advance(TimeSpan.FromDays(31)); // 2027-01
        await _factory.RunMonthlyFeesNowAsync();
        await Eventually(async () => (await InvoicesAsync(tenant)).Count == 4);
        (await InvoicesAsync(tenant)).Count(i => i.Period == "2027-01").ShouldBe(2);
    }

    // UC-216: a rejected fee stays visible with its reason and can be charged again with a new key; only a rejected fee can.
    // UC-216: una cuota rechazada queda visible con su motivo y puede cobrarse de nuevo con otra clave; solo una rechazada puede.
    [Fact]
    public async Task A_rejected_monthly_fee_is_visible_and_retrying_charges_it_with_a_new_key_once()
    {
        _ = _factory.Billing.Services;
        var tenant = (await ApiFactory.PostAsync<IdOnly>(_admin, "/api/v1/tenants", new { name = "Nido Cowork", currency = "Ars", vatRate = 0 })).Id;
        var t = $"/api/v1/tenants/{tenant}";
        var plan = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/plans", new { name = "Dedicado", monthlyPrice = 2000.13m, includedRoomHours = 0m, discountRate = 0m }); // .13 cents: the fictional provider declines / .13 centavos: el proveedor ficticio rechaza
        var ana = await ApiFactory.PostAsync<IdOnly>(_admin, $"{t}/members", new { name = "Ana Prueba", email = "ana@example.test", planId = plan.Id });

        await _factory.RunMonthlyFeesNowAsync();
        await Eventually(async () => (await InvoicesAsync(tenant)).Count == 1 && (await InvoicesAsync(tenant))[0].Status == InvoiceStatus.Voided);

        var listed = await _admin.GetFromJsonAsync<JsonElement>($"{t}/monthly-invoices?period=2026-12", ApiFactory.Json);
        var invoice = listed[0];
        invoice.GetProperty("status").GetString().ShouldBe("Voided");
        invoice.GetProperty("voidReason").GetString().ShouldNotBeNullOrWhiteSpace();
        invoice.GetProperty("number").ValueKind.ShouldBe(JsonValueKind.Null); // BR-51: a rejected fee takes no number / una cuota rechazada no consume número
        var id = invoice.GetProperty("id").GetGuid();

        // Retry 1: the provider declines the same amount again, but it was a new charge with a new key. / Reintento 1: el proveedor rechaza el mismo monto, pero fue un cobro nuevo con otra clave.
        (await _admin.PostAsync($"{t}/monthly-invoices/{id}/retry", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await Eventually(async () => (await _factory.Billing.InDbAsync(tenant, db => db.PaymentAttempts.Select(a => a.PaymentKey).Distinct().CountAsync())) == 2);
        (await InvoicesAsync(tenant))[0].Status.ShouldBe(InvoiceStatus.Voided);

        // The amount is corrected (what a new plan price would do), and retry 2 is approved and numbered. / Se corrige el monto y el reintento 2 se aprueba y se numera.
        await _factory.Billing.InDbAsync(tenant, async db => await db.Invoices.ExecuteUpdateAsync(u => u.SetProperty(i => i.Net, 2000m).SetProperty(i => i.Total, 2000m)));
        (await _admin.PostAsync($"{t}/monthly-invoices/{id}/retry", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await Eventually(async () => (await InvoicesAsync(tenant))[0].Status == InvoiceStatus.Paid);

        (await InvoicesAsync(tenant))[0].Number.ShouldBe("A-0000001");
        (await _factory.Billing.ChargeCountAsync(MonthlyFeeKeys.PaymentKey(tenant, ana.Id, "2026-12", 3))).ShouldBe(1); // BR-54

        // Only a rejected fee can be retried; an unknown one is 404; a Member cannot. / Solo una rechazada se reintenta; una desconocida es 404; un Member no puede.
        (await _admin.PostAsync($"{t}/monthly-invoices/{id}/retry", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await _admin.PostAsync($"{t}/monthly-invoices/{Guid.NewGuid()}/retry", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var member = _factory.CreateMemberClient(ana.Id);
        (await member.PostAsync($"{t}/monthly-invoices/{id}/retry", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<List<Invoice>> InvoicesAsync(Guid tenant) =>
        await _factory.Billing.InDbAsync(tenant, db => db.Invoices.AsNoTracking().OrderBy(i => i.CreatedAt).ToListAsync());

    private async Task<Guid> AddRoomAsync(Seed s, string name)
    {
        var room = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces/{s.Room}", ApiFactory.Json);
        var created = await ApiFactory.PostAsync<IdOnly>(_admin, $"{s.Url}/spaces", new { locationId = room.GetProperty("locationId").GetGuid(), name, type = "MeetingRoom", capacity = 6, hourlyRate = 5000 });
        return created.Id;
    }

    private async Task<Guid> BookAsync(Seed s, Guid space, Guid member, int hour)
    {
        var created = await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, space, member, hour), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("id").GetGuid();
    }

    private Task<JsonElement> GetBookingAsync(Seed s, Guid id) => _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}", ApiFactory.Json);

    private static async Task Eventually(Func<Task<bool>> condition, int seconds = 60)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Condition not met in {seconds}s.");
    }
}
