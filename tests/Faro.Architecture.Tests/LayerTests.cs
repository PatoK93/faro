using System.Reflection;
using NetArchTest.Rules;
using Shouldly;

namespace Faro.Architecture.Tests;

/// <summary>
/// UC-43 / UC-53 / NFR-04 / NFR-16: layer and module rules checked on every pull request. A failure names the offending types or assemblies.
/// UC-43 / UC-53 / NFR-04 / NFR-16: reglas de capas y de módulos en cada pull request. Una falla nombra los tipos o ensamblados que las rompen.
/// </summary>
public sealed class LayerTests
{
    private static readonly string[] DomainNamespaces =
        ["Faro.SharedKernel", "Faro.Tenants.Domain", "Faro.Bookings.Domain", "Faro.Billing.Domain", "Faro.Notifications.Domain"];

    public static TheoryData<string> Forbidden =>
        ["Faro.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "StackExchange.Redis", "Microsoft.Data.SqlClient", "MediatR", "Faro.Mediation", "Faro.Messaging", "Azure.Messaging"];

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void Domain_does_not_depend_on(string forbiddenNamespace)
    {
        foreach (var ns in DomainNamespaces)
        {
            var result = Types.InAssemblies(Modules.All).That().ResideInNamespace(ns)
                .Should().NotHaveDependencyOnAny(forbiddenNamespace).GetResult();

            result.IsSuccessful.ShouldBeTrue($"{ns} / " + Offenders(result));
        }
    }

    [Fact]
    public void Rules_inspect_real_types_not_an_empty_set()
    {
        // A namespace typo would make every rule above pass without checking anything. / Un error de tipeo en un namespace haría pasar toda regla sin chequear nada.
        foreach (var ns in DomainNamespaces.Concat(["Faro.Tenants.Application", "Faro.Bookings.Application", "Faro.Billing.Application", "Faro.Notifications.Application"]))
        {
            Types.InAssemblies(Modules.All).That().ResideInNamespace(ns).GetTypes().ShouldNotBeEmpty(ns);
        }
    }

    [Theory]
    [InlineData("Tenants")]
    [InlineData("Bookings")]
    [InlineData("Billing")]
    [InlineData("Notifications")]
    public void Domain_does_not_depend_on_its_own_application_layer(string module)
    {
        var result = Types.InAssemblies(Modules.All).That().ResideInNamespace($"Faro.{module}.Domain")
            .Should().NotHaveDependencyOnAny($"Faro.{module}.Application").GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    [Fact]
    public void Each_module_references_only_what_the_dependency_map_allows()
    {
        foreach (var (assembly, allowed) in Modules.Allowed)
        {
            var references = assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Faro.", StringComparison.Ordinal));

            references.Except(allowed).ShouldBeEmpty($"{assembly.GetName().Name} references a module it must not see / referencia un módulo que no debe ver");
        }
    }

    [Fact]
    public void Notifications_sees_Bookings_only_through_its_contract()
    {
        var result = Types.InAssembly(Modules.Notifications).Should().NotHaveDependencyOnAny("Faro.Bookings.Domain", "Faro.Bookings.Application", "Faro.Tenants").GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    [Fact]
    public void Billing_is_a_separate_service_the_monolith_talks_to_only_through_messages_and_HTTP()
    {
        // ADR-007: Billing was extracted. Bookings and Notifications know it only by Faro.Billing.Contracts; the API host does not even load its code.
        // ADR-007: Facturación se extrajo. Reservas y Notificaciones la conocen solo por Faro.Billing.Contracts; el host de la API ni siquiera carga su código.
        foreach (var assembly in new[] { Modules.Bookings, Modules.Notifications, Modules.Tenants, Modules.Api })
        {
            assembly.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain("Faro.Billing", $"{assembly.GetName().Name} must not reference the extracted Billing code");
            assembly.GetReferencedAssemblies().Select(a => a.Name).ShouldNotContain("Faro.Billing.Service");
        }

        var billing = Types.InAssembly(Modules.Billing).Should().NotHaveDependencyOnAny("Faro.Bookings", "Faro.Tenants", "Faro.Api", "Faro.Notifications").GetResult();
        billing.IsSuccessful.ShouldBeTrue(Offenders(billing));
    }

    [Fact]
    public void Messaging_infrastructure_depends_on_no_module()
    {
        var result = Types.InAssembly(Modules.Messaging).Should().NotHaveDependencyOnAny("Faro.Tenants", "Faro.Bookings", "Faro.Billing", "Faro.Notifications", "Faro.Api").GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    [Fact]
    public void Tenants_does_not_depend_on_any_other_module()
    {
        var result = Types.InAssembly(Modules.Tenants)
            .Should().NotHaveDependencyOnAny("Faro.Bookings", "Faro.Billing", "Faro.Notifications", "Faro.Api", "Faro.Messaging").GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    [Fact]
    public void Production_code_does_not_reference_test_assemblies()
    {
        var references = Modules.All.SelectMany(a => a.GetReferencedAssemblies()).Select(a => a.Name!);

        references.ShouldNotContain(n => n.Contains("Tests", StringComparison.Ordinal) || n.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Domain_errors_derive_from_DomainException()
    {
        var result = Types.InAssemblies([Modules.Tenants, Modules.Bookings]).That().ResideInNamespaceContaining(".Domain").And().HaveNameEndingWith("Exception")
            .Should().Inherit<Faro.SharedKernel.DomainException>().GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    private static string Offenders(NetArchTest.Rules.TestResult result) =>
        "Offending types / Tipos que rompen la regla: " + string.Join(", ", (result.FailingTypes ?? []).Select(t => t.FullName));
}
