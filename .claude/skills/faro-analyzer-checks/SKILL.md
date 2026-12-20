---
name: faro-analyzer-checks
description: Run Faro's step 26 checks locally - the FARO001 analyzer tests, the JSON source-generator equivalence test, the whole-solution build with the analyzer on, and the dotnet-labs step-26 lab (generator, analyzer with code fix, Native AOT in Docker). Use before closing a change that touches src/Faro.Analyzers, FaroJsonContext, Directory.Build.props or TimeProvider use. / Correr los controles del paso 26 en local.
---

# Faro analyzer checks / Controles del analizador

1. **Analyzer / Analizador:** `dotnet test tests/Faro.Analyzers.Tests` (7 tests: the five clock reads are flagged, `TimeProvider` and a same-named member of another type are not).
2. **Whole solution with the rule on / Solución con la regla activa:** `dotnet build Faro.sln -c Release`. FARO001 is an error in `src/` and `services/` (not in `*.Tests`): a `DateTime.UtcNow` there breaks the build. Prove the wiring once by adding one to any `src/` file and removing it. / Una lectura directa del reloj en `src/` rompe el build.
3. **JSON columns / Columnas JSON:** `dotnet test tests/Faro.Api.Tests --filter "FullyQualifiedName~JsonColumnsTests"`: the source-generated metadata writes the same JSON as the reflection options used before (ADR-043).
4. **Lab / Lab:** `cd D:\dotnet-labs; dotnet test step-26-dotnet-advanced/step-26-dotnet-advanced.slnx` (12 tests), then `step-26-dotnet-advanced/measure.ps1` for Native AOT against JIT (builds inside Docker: this PC has no C++ toolchain; brings its containers down).
5. A Roslyn analyzer targets `netstandard2.0` and Roslyn 4.14 so any SDK and Visual Studio load it; never reference `Workspaces` from the analyzer assembly (RS1038), put the code fix in its own project. / El analizador apunta a netstandard2.0 y Roslyn 4.14; el arreglo de código va en su propio proyecto.
