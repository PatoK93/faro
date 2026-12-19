using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;

namespace Faro.Api.Tests;

/// <summary>
/// Tokens signed with a key made for the test run, in the shape the identity provider issues (same claims as the Keycloak realm). The API under test trusts this key
/// instead of Keycloak's, so the whole validation (signature, issuer, audience, expiry, roles, tenant) runs for real without a provider in most tests.
/// Tokens firmados con una clave creada para la corrida de pruebas, con la forma que emite el proveedor de identidad (mismos claims que el realm de Keycloak). La API
/// bajo prueba confía en esta clave en lugar de la de Keycloak, así toda la validación (firma, emisor, audiencia, vencimiento, roles, tenant) corre de verdad sin proveedor en casi todos los tests.
/// </summary>
internal static partial class TestTokens
{
    public const string Issuer = "https://idp.test.faro/realms/faro";
    public const string Audience = "faro-api";

    private static readonly RSA Rsa = RSA.Create(2048);
    private static readonly RsaSecurityKey Key = new(Rsa) { KeyId = "faro-test" };

    public static SecurityKey PublicKey => new RsaSecurityKey(Rsa.ExportParameters(false)) { KeyId = "faro-test" };

    /// <summary>A token for a user of <paramref name="tenant"/>. The options let a test break exactly one thing. / Un token para un usuario de <paramref name="tenant"/>. Las opciones dejan romper exactamente una cosa.</summary>
    public static string Issue(
        Guid tenant,
        string role,
        Guid? member = null,
        string? subject = null,
        DateTimeOffset? expires = null,
        string audience = Audience,
        string issuer = Issuer,
        SecurityKey? signWith = null,
        string algorithm = SecurityAlgorithms.RsaSha256)
    {
        var claims = new List<Claim> { new("sub", subject ?? "user-" + role.ToUpperInvariant() + "-" + tenant.ToString("N")[..8]), new("roles", role), new("tenant_id", tenant.ToString()) };
        if (member is not null)
        {
            claims.Add(new Claim("member_id", member.Value.ToString()));
        }

        var now = DateTime.UtcNow;
        var expiry = expires?.UtcDateTime ?? now.AddMinutes(10);
        var notBefore = expiry < now ? expiry.AddMinutes(-5) : now.AddMinutes(-1); // an already expired token still has a valid start / un token ya vencido igual tiene un inicio válido
        var credentials = new SigningCredentials(signWith ?? Key, algorithm);
        var jwt = new JwtSecurityToken(issuer, audience, claims, notBefore, expiry, credentials);
        // roles must be an array when there is more than one; here one value, as the provider sends for one role. / roles es arreglo si hay más de uno; acá un valor, como manda el proveedor con un rol.
        return new JwtSecurityTokenHandler { SetDefaultTimesOnTokenCreation = false }.WriteToken(jwt);
    }

    /// <summary>A platform operator token: PlatformAdmin and no tenant at all, as the identity provider issues it (BR-63). / Un token de operador de plataforma: PlatformAdmin y ningún tenant, como lo emite el proveedor de identidad (BR-63).</summary>
    public static string IssuePlatform(string? subject = null)
    {
        var now = DateTime.UtcNow;
        var jwt = new JwtSecurityToken(Issuer, Audience, [new Claim("sub", subject ?? "user-platform"), new Claim("roles", Roles.PlatformAdmin)], now.AddMinutes(-1), now.AddMinutes(10), new SigningCredentials(Key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler { SetDefaultTimesOnTokenCreation = false }.WriteToken(jwt);
    }

    /// <summary>Handler that signs every request with a token chosen from the URL tenant. / Manejador que firma cada pedido con un token elegido según el tenant de la URL.</summary>
    internal sealed partial class AutoAuth(string role, Guid? member, Guid? fallbackTenant = null) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var match = TenantInPath().Match(request.RequestUri?.AbsolutePath ?? string.Empty);
            if (!match.Success && fallbackTenant is null && role == Roles.TenantAdmin)
            {
                // A call with no tenant in the route (POST /tenants, platform surface) is the platform operator's, not a tenant admin's (BR-63). / Un pedido sin tenant en la ruta (POST /tenants, superficie de plataforma) es del operador de plataforma, no de un admin de tenant (BR-63).
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", IssuePlatform());
                return base.SendAsync(request, cancellationToken);
            }

            var tenant = match.Success ? Guid.Parse(match.Groups[1].Value) : fallbackTenant ?? Guid.NewGuid();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Issue(tenant, role, member));
            return base.SendAsync(request, cancellationToken);
        }

        [GeneratedRegex("/tenants/([0-9a-fA-F-]{36})", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
        private static partial Regex TenantInPath();
    }
}

/// <summary>Role names as the tokens carry them (the API's own constants are internal to its assembly). / Nombres de rol como los llevan los tokens (las constantes de la API son internas de su ensamblado).</summary>
internal static class Roles
{
    public const string Member = "Member";
    public const string Operator = "Operator";
    public const string TenantAdmin = "TenantAdmin";
    public const string PlatformAdmin = "PlatformAdmin";
}
