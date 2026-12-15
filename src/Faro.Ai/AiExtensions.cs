using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using OllamaSharp;

namespace Faro.Ai;

/// <summary>Registers the assistant. The provider is chosen when the client is first resolved, so configuration and test overrides apply (UC-120). / Registra el asistente. El proveedor se elige al resolver el cliente por primera vez, así valen la configuración y los overrides de tests (UC-120).</summary>
public static class AiExtensions
{
    public static IServiceCollection AddFaroAi(this IServiceCollection services, IConfiguration _)
    {
        services.AddOptions<AiOptions>().BindConfiguration(AiOptions.Section).ValidateDataAnnotations().ValidateOnStart();

        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            // Anthropic has no embeddings endpoint: embeddings are local (Ollama) unless the fake provider is on. / Anthropic no tiene embeddings: son locales (Ollama) salvo con el proveedor falso.
            return o.Provider == AiProvider.Fake ? new FakeEmbeddingGenerator(o.EmbeddingDimensions) : new OllamaApiClient(o.OllamaUrl, o.OllamaEmbeddingModel);
        });

        services.AddSingleton<IChatClient>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            IChatClient inner = o.Provider switch
            {
                AiProvider.Fake => new FakeChatClient(),
                AiProvider.Ollama => new OllamaApiClient(o.OllamaUrl, o.OllamaChatModel),
                AiProvider.Anthropic => new AnthropicClient { ApiKey = o.AnthropicApiKey ?? throw new InvalidOperationException("Set Ai:AnthropicApiKey (dotnet user-secrets). / Configurá Ai:AnthropicApiKey (user-secrets).") }
                    .AsIChatClient(o.AnthropicModel),
                _ => throw new InvalidOperationException($"Unknown AI provider {o.Provider}."),
            };
            return new ChatClientBuilder(inner).UseFunctionInvocation().Build(sp);
        });

        services.AddSingleton<IPolicyStore>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>();
            if (string.IsNullOrWhiteSpace(o.Value.VectorConnectionString))
            {
                return new InMemoryPolicyStore();
            }

            var builder = new NpgsqlDataSourceBuilder(o.Value.VectorConnectionString);
            builder.UseVector();
            return new PgVectorPolicyStore(builder.Build(), o);
        });

        services.AddSingleton<IndexFreshness>();
        services.AddScoped<PolicyIngestor>();
        services.AddScoped<AssistantService>();
        return services;
    }
}
