using System.Security.Claims;
using Faro.Api.Security;
using Faro.Api.Services;
using Faro.Azure;
using Faro.Bookings.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FeatureManagement;

namespace Faro.Api.Tests;

/// <summary>
/// Step 12 without Azure: the feature flag that turns the availability cache on and off (UC-93, NFR-39), the claim mapping that lets Entra ID tokens work (UC-94, NFR-40)
/// and the guarantee that without Azure settings nothing changes (UC-92, NFR-38). No infrastructure needed.
/// Paso 12 sin Azure: el feature flag que enciende y apaga la caché de disponibilidad (UC-93, NFR-39), el mapeo de claims que hace andar los tokens de Entra ID (UC-94, NFR-40)
/// y la garantía de que sin configuración de Azure nada cambia (UC-92, NFR-38). No necesita infraestructura.
/// </summary>
public sealed class AzureIntegrationTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 14);
    private static readonly SpaceAvailability Value = new(Space, "Sala", Guid.NewGuid(), "America/Argentina/Buenos_Aires", []);

    private static (FlaggedAvailabilityCache Cache, RecordingCache Inner, ReloadableSource Config) CreateCache(string? flag)
    {
        var settings = new Dictionary<string, string?>();
        if (flag is not null)
        {
            settings["FeatureManagement:availability-cache"] = flag;
        }

        var source = new ReloadableSource(settings);
        var config = new ConfigurationBuilder().Add(source).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddFeatureManagement();
        var features = services.BuildServiceProvider().GetRequiredService<IFeatureManager>();
        var inner = new RecordingCache();
        return (new FlaggedAvailabilityCache(inner, features), inner, source);
    }

    [Fact]
    public async Task Flag_on_reads_and_writes_go_through_the_cache()
    {
        var (cache, inner, _) = CreateCache("true");
        await cache.SetAsync(Tenant, Space, Day, 60, Value, TestContext.Current.CancellationToken);
        var read = await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken);

        Assert.Equal(1, inner.Sets);
        Assert.Equal(1, inner.Gets);
        Assert.Same(Value, read);
    }

    [Fact]
    public async Task Flag_off_skips_the_cache_so_every_read_goes_to_the_database()
    {
        var (cache, inner, _) = CreateCache("false");
        await cache.SetAsync(Tenant, Space, Day, 60, Value, TestContext.Current.CancellationToken);
        var read = await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken);

        Assert.Equal(0, inner.Sets);
        Assert.Equal(0, inner.Gets);
        Assert.Null(read);
    }

    [Fact]
    public async Task A_missing_flag_means_off()
    {
        var (cache, inner, _) = CreateCache(null);
        Assert.Null(await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken));
        Assert.Equal(0, inner.Gets);
    }

    // UC-231: the flag targets tenants. Tenant A is in the audience, tenant B is not; a percentage spreads whole tenants, so the same tenant always gets the same answer.
    // UC-231: el flag apunta a tenants. El tenant A está en la audiencia, el B no; un porcentaje reparte tenants enteros, así el mismo tenant siempre recibe la misma respuesta.
    private static (FlaggedAvailabilityCache Cache, RecordingCache Inner) CreateTargetedCache(Guid inAudience, int defaultPercentage)
    {
        var settings = new Dictionary<string, string?>
        {
            ["FeatureManagement:availability-cache:EnabledFor:0:Name"] = "Microsoft.Targeting",
            ["FeatureManagement:availability-cache:EnabledFor:0:Parameters:Audience:Groups:0:Name"] = inAudience.ToString(),
            ["FeatureManagement:availability-cache:EnabledFor:0:Parameters:Audience:Groups:0:RolloutPercentage"] = "100",
            ["FeatureManagement:availability-cache:EnabledFor:0:Parameters:Audience:DefaultRolloutPercentage"] = defaultPercentage.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddFeatureManagement();
        var inner = new RecordingCache();
        return (new FlaggedAvailabilityCache(inner, services.BuildServiceProvider().GetRequiredService<IFeatureManager>()), inner);
    }

    [Fact]
    public async Task Targeting_turns_the_cache_on_only_for_the_tenants_in_the_audience()
    {
        var other = Guid.NewGuid();
        var (cache, inner) = CreateTargetedCache(Tenant, defaultPercentage: 0);

        await cache.SetAsync(Tenant, Space, Day, 60, Value, TestContext.Current.CancellationToken);
        await cache.SetAsync(other, Space, Day, 60, Value, TestContext.Current.CancellationToken);

        Assert.Same(Value, await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken));
        Assert.Null(await cache.GetAsync(other, Space, Day, 60, TestContext.Current.CancellationToken));
        Assert.Equal(1, inner.Sets);
        Assert.Equal(1, inner.Gets);
    }

    [Fact]
    public async Task A_percentage_rollout_gives_each_tenant_a_stable_answer()
    {
        var (cache, inner) = CreateTargetedCache(Guid.NewGuid(), defaultPercentage: 50);
        var tenants = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList();

        foreach (var t in tenants)
        {
            await cache.GetAsync(t, Space, Day, 60, TestContext.Current.CancellationToken);
        }

        var firstPass = inner.Gets;
        foreach (var t in tenants)
        {
            await cache.GetAsync(t, Space, Day, 60, TestContext.Current.CancellationToken);
        }

        Assert.Equal(firstPass * 2, inner.Gets); // the same tenants hit the cache again / los mismos tenants vuelven a pasar por la caché
        Assert.InRange(firstPass, 60, 140); // about half of 200 tenants / cerca de la mitad de 200 tenants
    }

    [Fact]
    public async Task The_flag_flips_without_restarting_and_invalidation_always_runs()
    {
        var (cache, inner, config) = CreateCache("true");
        await cache.SetAsync(Tenant, Space, Day, 60, Value, TestContext.Current.CancellationToken);

        config.Update("FeatureManagement:availability-cache", "false"); // what App Configuration refresh does / lo que hace el refresco de App Configuration
        await cache.SetAsync(Tenant, Space, Day, 60, Value, TestContext.Current.CancellationToken);
        Assert.Null(await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken));
        await cache.InvalidateSpaceAsync(Tenant, Space, TestContext.Current.CancellationToken); // a booking changed while the cache was paused / una reserva cambió con la caché en pausa

        config.Update("FeatureManagement:availability-cache", "true");
        Assert.NotNull(await cache.GetAsync(Tenant, Space, Day, 60, TestContext.Current.CancellationToken));

        Assert.Equal(1, inner.Sets);
        Assert.Equal(1, inner.Gets);
        Assert.Equal(1, inner.Invalidations);
    }

    [Fact]
    public void Entra_extension_claims_are_copied_to_the_canonical_names()
    {
        var tenant = Guid.NewGuid().ToString();
        var member = Guid.NewGuid().ToString();
        var identity = new ClaimsIdentity([new Claim("extension_abc_tenantId", tenant), new Claim("extension_abc_memberId", member)], "test");

        FaroAuthExtensions.MapClaim(identity, "extension_abc_tenantId", FaroClaims.TenantId);
        FaroAuthExtensions.MapClaim(identity, "extension_abc_memberId", FaroClaims.MemberId);

        Assert.Equal(tenant, identity.FindFirst(FaroClaims.TenantId)?.Value);
        Assert.Equal(member, identity.FindFirst(FaroClaims.MemberId)?.Value);
    }

    [Fact]
    public void A_token_can_never_override_a_real_tenant_id_with_a_mapped_claim()
    {
        var real = Guid.NewGuid().ToString();
        var identity = new ClaimsIdentity([new Claim(FaroClaims.TenantId, real), new Claim("extension_abc_tenantId", Guid.NewGuid().ToString())], "test");

        FaroAuthExtensions.MapClaim(identity, "extension_abc_tenantId", FaroClaims.TenantId);

        Assert.Equal(real, Assert.Single(identity.FindAll(FaroClaims.TenantId)).Value);
    }

    [Fact]
    public void Mapping_does_nothing_for_the_default_names_or_a_missing_claim()
    {
        var identity = new ClaimsIdentity([new Claim(FaroClaims.TenantId, "t")], "test");
        FaroAuthExtensions.MapClaim(identity, FaroClaims.TenantId, FaroClaims.TenantId);
        FaroAuthExtensions.MapClaim(identity, "not_there", FaroClaims.MemberId);

        Assert.Single(identity.Claims);
    }

    [Fact]
    public void Without_azure_settings_no_configuration_source_is_added()
    {
        var builder = WebApplication.CreateBuilder();
        var before = ((IConfigurationBuilder)builder.Configuration).Sources.Count;

        builder.AddFaroAzure();

        Assert.Equal(before, ((IConfigurationBuilder)builder.Configuration).Sources.Count);
    }

    /// <summary>A configuration source that can change while running and announces it, like App Configuration's refresh does. / Una fuente de configuración que cambia en ejecución y lo avisa, como el refresco de App Configuration.</summary>
    private sealed class ReloadableSource(Dictionary<string, string?> initial) : ConfigurationProvider, IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder)
        {
            foreach (var pair in initial)
            {
                Data[pair.Key] = pair.Value;
            }

            return this;
        }

        public void Update(string key, string value)
        {
            Data[key] = value;
            OnReload();
        }
    }

    private sealed class RecordingCache : IAvailabilityCache
    {
        public int Gets { get; private set; }

        public int Sets { get; private set; }

        public int Invalidations { get; private set; }

        public Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct)
        {
            Gets++;
            return Task.FromResult<SpaceAvailability?>(Value);
        }

        public Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct)
        {
            Sets++;
            return Task.CompletedTask;
        }

        public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
        {
            Invalidations++;
            return Task.CompletedTask;
        }
    }
}
