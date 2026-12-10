using System.Reflection;
using NetArchTest.Rules;
using Shouldly;

namespace Faro.Architecture.Tests;

/// <summary>
/// UC-43 / NFR-16: layer rules checked on every pull request. A failure names the offending types.
/// UC-43 / NFR-16: reglas de capas en cada pull request. Una falla nombra los tipos que las rompen.
/// </summary>
public sealed class LayerTests
{
    private static readonly Assembly Domain = typeof(Faro.Domain.DomainException).Assembly;
    private static readonly Assembly Api = Assembly.Load("Faro.Api");

    [Theory]
    [InlineData("Faro.Api")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("StackExchange.Redis")]
    [InlineData("Microsoft.Data.SqlClient")]
    public void Domain_does_not_depend_on(string forbiddenNamespace)
    {
        var result = Types.InAssembly(Domain).Should().NotHaveDependencyOnAny(forbiddenNamespace).GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    [Fact]
    public void Domain_references_no_project_or_package_assembly()
    {
        var allowed = new[] { "System", "Microsoft.Extensions", "netstandard", "mscorlib" };
        var references = Domain.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !allowed.Any(a => n.StartsWith(a, StringComparison.Ordinal)));

        references.ShouldBeEmpty();
    }

    [Fact]
    public void Production_code_does_not_reference_test_assemblies()
    {
        var references = Domain.GetReferencedAssemblies().Concat(Api.GetReferencedAssemblies()).Select(a => a.Name!);

        references.ShouldNotContain(n => n.Contains("Tests", StringComparison.Ordinal) || n.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Domain_errors_derive_from_DomainException()
    {
        var result = Types.InAssembly(Domain).That().HaveNameEndingWith("Exception").Should().Inherit<Faro.Domain.DomainException>().Or().HaveName("DomainException").GetResult();

        result.IsSuccessful.ShouldBeTrue(Offenders(result));
    }

    private static string Offenders(NetArchTest.Rules.TestResult result) =>
        "Offending types / Tipos que rompen la regla: " + string.Join(", ", (result.FailingTypes ?? []).Select(t => t.FullName));
}
