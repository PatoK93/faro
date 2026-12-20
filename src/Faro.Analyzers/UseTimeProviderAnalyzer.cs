using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Faro.Analyzers;

/// <summary>
/// FARO001: the wall clock is read only through <c>TimeProvider</c> (project convention, tests control time). Flags <c>DateTime.Now/UtcNow/Today</c> and <c>DateTimeOffset.Now/UtcNow</c>.
/// FARO001: el reloj se lee solo por <c>TimeProvider</c> (convención del proyecto, los tests controlan el tiempo). Marca <c>DateTime.Now/UtcNow/Today</c> y <c>DateTimeOffset.Now/UtcNow</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UseTimeProviderAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "FARO001";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Read time through TimeProvider / Leer el tiempo por TimeProvider",
        messageFormat: "'{0}' reads the wall clock directly; inject and use TimeProvider instead / lee el reloj directo; inyectar y usar TimeProvider",
        category: "Faro.Design",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Faro stores UTC and tests control time with a fake TimeProvider (OD-01). / Faro guarda UTC y los tests controlan el tiempo con un TimeProvider falso (OD-01).");

    private static readonly ImmutableHashSet<string> Members = ImmutableHashSet.Create("Now", "UtcNow", "Today");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var dateTime = start.Compilation.GetTypeByMetadataName("System.DateTime");
            var offset = start.Compilation.GetTypeByMetadataName("System.DateTimeOffset");
            if (dateTime is null && offset is null)
            {
                return;
            }

            start.RegisterOperationAction(
                ctx =>
                {
                    var property = ((IPropertyReferenceOperation)ctx.Operation).Property;
                    if (!property.IsStatic || !Members.Contains(property.Name))
                    {
                        return;
                    }

                    var owner = property.ContainingType;
                    if (SymbolEqualityComparer.Default.Equals(owner, dateTime) || SymbolEqualityComparer.Default.Equals(owner, offset))
                    {
                        ctx.ReportDiagnostic(Diagnostic.Create(Rule, ctx.Operation.Syntax.GetLocation(), owner.Name + "." + property.Name));
                    }
                },
                OperationKind.PropertyReference);
        });
    }
}
