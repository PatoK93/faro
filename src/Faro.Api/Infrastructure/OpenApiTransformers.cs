using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Shapes the OpenAPI document so a generated client (NSwag, step 5B) is clean: fixed /api/v1 paths,
/// plain numbers and the Problem Details error shape declared on every operation.
/// Deja el documento OpenAPI listo para un cliente generado (NSwag, paso 5B): rutas /api/v1 fijas,
/// números simples y la forma de error Problem Details declarada en cada operación.
/// </summary>
internal static class OpenApiTransformers
{
    private const string ProblemSchema = "ProblemDetails";
    private static readonly string[] ProblemStatuses = ["400", "401", "403", "404", "409", "422", "429"];

    public static OpenApiOptions AddFaroTransformers(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            FixVersionInPaths(document);
            AddProblemDetails(document);
            AddBearerScheme(document);
            return Task.CompletedTask;
        });
        options.AddSchemaTransformer((schema, _, _) =>
        {
            // .NET accepts "5" for a number, so it documents integer|string; the contract is a plain number.
            // .NET acepta "5" para un número, entonces documenta integer|string; el contrato es un número simple.
            if (schema.Type is { } t && t.HasFlag(JsonSchemaType.String) && (t.HasFlag(JsonSchemaType.Integer) || t.HasFlag(JsonSchemaType.Number)))
            {
                schema.Type = t & ~JsonSchemaType.String;
                schema.Pattern = null;
            }

            return Task.CompletedTask;
        });
        return options;
    }

    /// <summary>Declares the JWT bearer scheme and requires it on every operation, so the contract says the API is not open (API2, API9). / Declara el esquema bearer JWT y lo exige en toda operación, así el contrato dice que la API no es abierta (API2, API9).</summary>
    private static void AddBearerScheme(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token from the identity provider (OIDC, authorization code with PKCE). / Token de acceso del proveedor de identidad (OIDC, authorization code con PKCE).",
        };
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
    }

    private static void FixVersionInPaths(OpenApiDocument document)
    {
        if (document.Paths is null)
        {
            return;
        }

        var fixedPaths = new OpenApiPaths();
        foreach (var (path, item) in document.Paths)
        {
            fixedPaths[path.Replace("/v{version}/", "/v1/", StringComparison.Ordinal)] = item;
        }

        document.Paths = fixedPaths;
    }

    private static void AddProblemDetails(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        document.Components.Schemas[ProblemSchema] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = "RFC 9457 Problem Details; code and rule appear on business-rule errors. / Problem Details (RFC 9457); code y rule aparecen en errores de reglas de negocio.",
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["type"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                ["detail"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["instance"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["correlationId"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["code"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["rule"] = new OpenApiSchema { Type = JsonSchemaType.String },
            },
        };

        foreach (var item in document.Paths.Values)
        {
            if (item.Operations is null)
            {
                continue;
            }

            foreach (var operation in item.Operations.Values)
            {
                operation.Responses ??= [];
                foreach (var status in ProblemStatuses)
                {
                    operation.Responses.TryAdd(status, new OpenApiResponse
                    {
                        Description = "Problem Details",
                        Content = new Dictionary<string, OpenApiMediaType>
                        {
                            ["application/problem+json"] = new() { Schema = new OpenApiSchemaReference(ProblemSchema, document) },
                        },
                    });
                }
            }
        }
    }
}
