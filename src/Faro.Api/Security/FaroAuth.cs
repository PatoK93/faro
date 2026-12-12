using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Faro.Api.Security;

/// <summary>Role names carried by the "roles" claim (BR-60). / Nombres de rol que lleva el claim "roles" (BR-60).</summary>
internal static class FaroRoles
{
    public const string Member = "Member";
    public const string Operator = "Operator";
    public const string TenantAdmin = "TenantAdmin";
}

/// <summary>Policy names (UC-72). / Nombres de policies (UC-72).</summary>
internal static class FaroPolicies
{
    /// <summary>Any signed-in role, and the token's tenant is the route's tenant. / Cualquier rol con sesión y el tenant del token es el de la ruta.</summary>
    public const string Tenant = "tenant";

    /// <summary>Operator or TenantAdmin of the route's tenant. / Operator o TenantAdmin del tenant de la ruta.</summary>
    public const string Staff = "staff";

    /// <summary>TenantAdmin of the route's tenant. / TenantAdmin del tenant de la ruta.</summary>
    public const string Admin = "admin";

    /// <summary>TenantAdmin, with no tenant in the route (creating tenants, administering queues). / TenantAdmin, sin tenant en la ruta (alta de tenants, administración de colas).</summary>
    public const string Platform = "platform";
}

/// <summary>Claim names the identity provider puts in the access token (UC-72, BR-61). / Nombres de claims que el proveedor de identidad pone en el token de acceso (UC-72, BR-61).</summary>
internal static class FaroClaims
{
    public const string TenantId = "tenant_id";
    public const string MemberId = "member_id";
    public const string Roles = "roles";
}

/// <summary>
/// Where tokens come from, bound from the "Auth" section: the identity provider's address and the audience this API accepts.
/// De dónde vienen los tokens, leído de la sección "Auth": la dirección del proveedor de identidad y la audiencia que acepta esta API.
/// </summary>
internal sealed class AuthOptions
{
    public const string Section = "Auth";

    /// <summary>Issuer URL of the OIDC provider (e.g. http://localhost:8180/realms/faro). Its signing keys are read from its discovery document. / URL del emisor OIDC (p. ej. http://localhost:8180/realms/faro). Sus claves de firma se leen de su documento de descubrimiento.</summary>
    [Required]
    public string Authority { get; set; } = string.Empty;

    /// <summary>Optional address of the discovery document when the API reaches the provider by another name than the browser does (inside a cluster: http://keycloak:8080/realms/faro/.well-known/openid-configuration). The issuer is still validated against Authority's token. / Dirección opcional del documento de descubrimiento cuando la API alcanza al proveedor por otro nombre que el navegador (dentro de un clúster). El emisor se sigue validando contra el token de Authority.</summary>
    public string? MetadataAddress { get; set; }

    [Required]
    public string Audience { get; set; } = "faro-api";

    /// <summary>False only for the local Keycloak over HTTP; production keeps it true. / False solo para el Keycloak local por HTTP; producción lo deja en true.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;
}

/// <summary>
/// Reads the authenticated user the same way everywhere (one place that knows the claim names).
/// Lee al usuario autenticado igual en todos lados (un solo lugar que conoce los nombres de los claims).
/// </summary>
internal sealed class CurrentUser(IHttpContextAccessor accessor)
{
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    public string? Subject => Principal.FindFirstValue("sub");

    public Guid? TenantId => Guid.TryParse(Principal.FindFirstValue(FaroClaims.TenantId), out var id) ? id : null;

    public Guid? MemberId => Guid.TryParse(Principal.FindFirstValue(FaroClaims.MemberId), out var id) ? id : null;

    public bool IsInRole(string role) => Principal.IsInRole(role);

    /// <summary>Operator or TenantAdmin: acts on behalf of any member of the tenant (BR-60). / Operator o TenantAdmin: actúa por cualquier miembro del tenant (BR-60).</summary>
    public bool IsStaff => IsInRole(FaroRoles.Operator) || IsInRole(FaroRoles.TenantAdmin);
}

/// <summary>The route names a tenant and it must be the token's (BR-61). / La ruta nombra un tenant y debe ser el del token (BR-61).</summary>
internal sealed class TenantRouteRequirement : IAuthorizationRequirement;

internal sealed class TenantRouteHandler(IHttpContextAccessor accessor) : AuthorizationHandler<TenantRouteRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TenantRouteRequirement requirement)
    {
        var http = accessor.HttpContext;
        var fromToken = context.User.FindFirstValue(FaroClaims.TenantId);
        if (http?.GetRouteValue("tenantId") is string fromRoute && fromToken is not null && string.Equals(fromRoute, fromToken, StringComparison.OrdinalIgnoreCase))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

internal static partial class AuthLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Token rejected: {Reason}")]
    public static partial void TokenRejected(ILogger logger, string reason);
}

internal static class FaroAuthExtensions
{
    /// <summary>
    /// JWT bearer (UC-71) plus the role and tenant policies (UC-72). The fallback policy asks for a signed-in user on every endpoint that says nothing
    /// else, so a forgotten endpoint is closed, not open (NFR-25).
    /// JWT bearer (UC-71) más las policies de rol y tenant (UC-72). La policy por defecto pide usuario con sesión en todo endpoint que no diga otra cosa,
    /// así un endpoint olvidado queda cerrado y no abierto (NFR-25).
    /// </summary>
    public static IServiceCollection AddFaroAuth(this IServiceCollection services)
    {
        services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.Section).ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpContextAccessor();
        services.AddScoped<CurrentUser>();
        services.AddSingleton<IAuthorizationHandler, TenantRouteHandler>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IOptions<AuthOptions>>((jwt, auth) =>
        {
            var options = auth.Value;
            jwt.Authority = options.Authority;
            if (!string.IsNullOrWhiteSpace(options.MetadataAddress))
            {
                jwt.MetadataAddress = options.MetadataAddress;
            }

            jwt.RequireHttpsMetadata = options.RequireHttpsMetadata;
            jwt.MapInboundClaims = false; // keep "sub", "roles", "tenant_id" as they are in the token / dejar "sub", "roles", "tenant_id" como vienen en el token
            // A rejected token is logged by kind (expired, bad signature, wrong audience...), never with the token itself. / Un token rechazado se registra por tipo (vencido, firma mala, audiencia errónea...), nunca con el token.
            jwt.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = ctx =>
                {
                    AuthLog.TokenRejected(ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Faro.Auth"), ctx.Exception.GetType().Name + ": " + ctx.Exception.Message.Split('\n')[0]);
                    return Task.CompletedTask;
                },
            };
            jwt.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidAudience = options.Audience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "preferred_username",
                RoleClaimType = FaroClaims.Roles,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256], // never "none", never HMAC from the public keys / nunca "none", nunca HMAC con las claves públicas
            };
        });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(FaroPolicies.Tenant, p => p.RequireAuthenticatedUser().RequireRole(FaroRoles.Member, FaroRoles.Operator, FaroRoles.TenantAdmin).AddRequirements(new TenantRouteRequirement()))
            .AddPolicy(FaroPolicies.Staff, p => p.RequireAuthenticatedUser().RequireRole(FaroRoles.Operator, FaroRoles.TenantAdmin).AddRequirements(new TenantRouteRequirement()))
            .AddPolicy(FaroPolicies.Admin, p => p.RequireAuthenticatedUser().RequireRole(FaroRoles.TenantAdmin).AddRequirements(new TenantRouteRequirement()))
            .AddPolicy(FaroPolicies.Platform, p => p.RequireAuthenticatedUser().RequireRole(FaroRoles.TenantAdmin));
        return services;
    }
}
