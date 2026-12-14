using Faro.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Faro.Ai.Tests;

/// <summary>UC-120: the provider changes by configuration only. / UC-120: el proveedor cambia solo por configuración.</summary>
public sealed class ProviderTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddFaroAi(config);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData("Fake")]
    [InlineData("Ollama")]
    [InlineData("Anthropic")]
    public void Each_provider_resolves_behind_IChatClient_with_no_code_change(string provider)
    {
        using var sp = Build(new() { ["Ai:Provider"] = provider, ["Ai:AnthropicApiKey"] = "<API_KEY>" });
        sp.GetRequiredService<IChatClient>().ShouldNotBeNull();
        sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>().ShouldNotBeNull();
        sp.GetRequiredService<IPolicyStore>().ShouldBeOfType<InMemoryPolicyStore>();
    }

    [Fact]
    public void Anthropic_without_a_key_fails_with_a_clear_message()
    {
        using var sp = Build(new() { ["Ai:Provider"] = "Anthropic" });
        Should.Throw<InvalidOperationException>(() => sp.GetRequiredService<IChatClient>()).Message.ShouldContain("AnthropicApiKey");
    }

    [Fact]
    public void A_connection_string_selects_the_pgvector_store()
    {
        using var sp = Build(new() { ["Ai:Provider"] = "Fake", ["Ai:VectorConnectionString"] = "Host=localhost;Database=faro_ai;Username=u;Password=<PASSWORD>" });
        sp.GetRequiredService<IPolicyStore>().ShouldBeOfType<PgVectorPolicyStore>();
    }
}
