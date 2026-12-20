using System.Collections.Immutable;
using Shouldly;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Faro.Analyzers.Tests;

/// <summary>
/// FARO001 flags a direct read of the wall clock and nothing else (ADR-043). The snippets are compiled in memory against the runtime's own assemblies.
/// FARO001 marca la lectura directa del reloj y nada más (ADR-043). Los fragmentos se compilan en memoria contra los ensamblados del propio runtime.
/// </summary>
public class UseTimeProviderAnalyzerTests
{
    private static readonly ImmutableArray<MetadataReference> References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))];

    private static async Task<string[]> Run(string code)
    {
        var tree = CSharpSyntaxTree.ParseText(code, cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("t", [tree], References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var diagnostics = await compilation.WithAnalyzers([new UseTimeProviderAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. diagnostics.Select(d => d.Id + ":" + d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Split(' ')[0])];
    }

    [Theory]
    [InlineData("DateTime.Now", "'DateTime.Now'")]
    [InlineData("DateTime.UtcNow", "'DateTime.UtcNow'")]
    [InlineData("DateTime.Today", "'DateTime.Today'")]
    [InlineData("DateTimeOffset.Now", "'DateTimeOffset.Now'")]
    [InlineData("DateTimeOffset.UtcNow", "'DateTimeOffset.UtcNow'")]
    public async Task A_direct_clock_read_is_flagged(string expression, string name)
    {
        var found = await Run($"class C {{ object M() => System.{expression}; }}");
        found.ShouldBe([$"FARO001:{name}"]);
    }

    [Fact]
    public async Task TimeProvider_and_other_date_members_are_not_flagged()
    {
        (await Run("class C { object M(System.TimeProvider t) => t.GetUtcNow(); object N() => System.DateTime.MinValue; object P() => System.DateTime.Parse(\"2026-01-01\"); }")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_member_with_the_same_name_on_another_type_is_not_flagged()
    {
        (await Run("class Clock { public static int Now => 1; } class C { int M() => Clock.Now; }")).ShouldBeEmpty();
    }
}
