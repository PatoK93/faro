using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace Faro.Ai;

/// <summary>
/// Deterministic embeddings: hashed bag of words, normalized. Words in common give similarity, so retrieval works without a model (tests, CI).
/// Embeddings deterministas: bolsa de palabras con hash, normalizada. Palabras en común dan similitud, así la recuperación anda sin modelo (tests, CI).
/// </summary>
public sealed class FakeEmbeddingGenerator(int dimensions) : IEmbeddingGenerator<string, Embedding<float>>
{
    public EmbeddingGeneratorMetadata Metadata { get; } = new("fake");

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var value in values)
        {
            result.Add(new Embedding<float>(Embed(value, dimensions)));
        }

        return Task.FromResult(result);
    }

    public static float[] Embed(string text, int dimensions)
    {
        ArgumentNullException.ThrowIfNull(text);
        var v = new float[dimensions];
        foreach (var word in FakeText.Words(text))
        {
            // FNV-1a: stable across runs (string.GetHashCode is not). / FNV-1a: estable entre corridas (string.GetHashCode no lo es).
            var h = 2166136261u;
            foreach (var ch in word)
            {
                h = (h ^ ch) * 16777619u;
            }

            v[h % (uint)dimensions] += 1f;
        }

        var norm = MathF.Sqrt(v.Sum(x => x * x));
        if (norm > 0)
        {
            for (var i = 0; i < v.Length; i++)
            {
                v[i] /= norm;
            }
        }

        return v;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType?.IsInstanceOfType(this) == true ? this : null;

    public void Dispose()
    {
    }
}

internal static partial class FakeText
{
    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "DE", "LA", "EL", "LOS", "LAS", "UN", "UNA", "EN", "Y", "O", "QUE", "SE", "ES", "POR", "PARA", "CON", "DEL", "AL", "MI", "CUAL", "CUÁL", "CUANTO", "CUÁNTO", "QUÉ", "COMO", "CÓMO",
    };

    public static IEnumerable<string> Words(string text) =>
        WordRegex().Matches(text.ToUpperInvariant()).Select(m => m.Value).Where(w => w.Length > 1 && !Stop.Contains(w));

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}

/// <summary>
/// Deterministic chat client for tests and CI: it answers from the retrieved context (extractive) and can call the availability tool.
/// It follows the same prompt contract as a real model, so the same pipeline and the same evaluation run on it (UC-120, UC-126).
/// Cliente de chat determinista para tests y CI: responde desde el contexto recuperado (extractivo) y puede llamar a la herramienta de disponibilidad.
/// Sigue el mismo contrato de prompt que un modelo real, así corren el mismo pipeline y la misma evaluación (UC-120, UC-126).
/// </summary>
public sealed partial class FakeChatClient : IChatClient
{
    public ChatClientMetadata Metadata { get; } = new("fake");

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        var toolResult = list.SelectMany(m => m.Contents).OfType<FunctionResultContent>().LastOrDefault();
        var userText = list.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var question = Between(userText, "<question>", "</question>");

        if (toolResult is not null)
        {
            return Task.FromResult(Reply(JsonSerializer.Serialize(new ModelAnswer(toolResult.Result?.ToString() ?? string.Empty, ["tool:check_availability"]))));
        }

        var date = DateRegex().Match(question);
        if (options?.Tools?.Any(t => t.Name == "check_availability") == true && Contains(question, "disponib") && date.Success)
        {
            var call = new FunctionCallContent("call-1", "check_availability", new Dictionary<string, object?> { ["date"] = date.Value, ["durationMinutes"] = 60 });
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [call])));
        }

        var chunks = ChunkRegex().Matches(Between(userText, "<context>", "</context>"))
            .Select(m => (Id: m.Groups[1].Value, Text: m.Groups[2].Value)).ToList();
        var q = FakeText.Words(question).ToHashSet(StringComparer.Ordinal);
        var best = chunks
            .Select(c => (c.Id, c.Text, Score: FakeText.Words(c.Text).Count(q.Contains)))
            .OrderByDescending(c => c.Score).FirstOrDefault();

        // A model that follows the rules says it does not know when the context does not answer. / Un modelo que sigue las reglas dice que no sabe cuando el contexto no responde.
        var minimum = Math.Max(1, (int)Math.Ceiling(q.Count / 3.0));
        var json = best.Id is not null && best.Score >= minimum
            ? JsonSerializer.Serialize(new ModelAnswer(best.Text, [best.Id]))
            : JsonSerializer.Serialize(new ModelAnswer("No lo sé: no encontré información sobre eso en las políticas.", []));
        return Task.FromResult(Reply(json));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The fake client does not stream. / El cliente falso no hace streaming.");

    public object? GetService(Type serviceType, object? serviceKey = null) => serviceType?.IsInstanceOfType(this) == true ? this : null;

    public void Dispose()
    {
    }

    private static ChatResponse Reply(string text) => new(new ChatMessage(ChatRole.Assistant, text));

    private static bool Contains(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static string Between(string text, string open, string close)
    {
        var a = text.IndexOf(open, StringComparison.Ordinal);
        var b = text.LastIndexOf(close, StringComparison.Ordinal);
        return a >= 0 && b > a ? text[(a + open.Length)..b] : string.Empty;
    }

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
    private static partial Regex DateRegex();

    [GeneratedRegex("<chunk id=\"([^\"]+)\">(.*?)</chunk>", RegexOptions.Singleline)]
    private static partial Regex ChunkRegex();
}
