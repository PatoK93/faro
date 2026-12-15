using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Faro.Ai;

/// <summary>Turns the policies of a tenant into indexed fragments; re-running it is idempotent by hash (UC-122). / Convierte las políticas de un tenant en fragmentos indexados; repetirlo es idempotente por hash (UC-122).</summary>
public sealed class PolicyIngestor(
    IPolicySource source,
    IPolicyStore store,
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    IndexFreshness? freshness = null,
    IOptions<AiOptions>? options = null,
    TimeProvider? time = null)
{
    private readonly IndexFreshness _freshness = freshness ?? new IndexFreshness();
    private readonly TimeSpan _maxAge = TimeSpan.FromMinutes(options?.Value.ReindexMinutes ?? 5);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<(int Added, int Removed)> IngestAsync(Guid tenantId, CancellationToken ct)
    {
        var docs = await source.GetDocumentsAsync(tenantId, ct).ConfigureAwait(false);
        var chunks = docs.SelectMany(d => Chunker.Split(tenantId, d)).ToList();
        var existing = (await store.ExistingHashesAsync(tenantId, ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

        var fresh = chunks.Where(c => !existing.Contains(c.Hash)).ToList();
        var vectors = fresh.Count == 0
            ? new GeneratedEmbeddings<Embedding<float>>()
            : await embeddings.GenerateAsync(fresh.Select(c => c.Text), cancellationToken: ct).ConfigureAwait(false);
        var byHash = fresh.Select((c, i) => (c.Hash, Vector: vectors[i].Vector)).ToDictionary(x => x.Hash, x => x.Vector, StringComparer.Ordinal);

        // Chunks already stored travel with an empty vector: the store keeps what it has. / Los fragmentos ya guardados viajan con vector vacío: el almacén conserva lo que tiene.
        var payload = chunks.Select(c => (c, byHash.TryGetValue(c.Hash, out var v) ? v : ReadOnlyMemory<float>.Empty)).ToList();
        return await store.SyncAsync(tenantId, payload, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps the index in step with the tenant's policies: re-checks them when the last check is older than <c>ReindexMinutes</c>. The check is idempotent by hash, so an unchanged policy costs no embedding and a changed one replaces the old fragments (TD-21).
    /// Mantiene el índice al día con las políticas del tenant: las revisa de nuevo si la última revisión supera <c>ReindexMinutes</c>. Es idempotente por hash: una política sin cambios no cuesta vectores y una cambiada reemplaza los fragmentos viejos (TD-21).
    /// </summary>
    public async Task EnsureIndexedAsync(Guid tenantId, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        if (_freshness.CheckedAt.TryGetValue(tenantId, out var last) && now - last < _maxAge)
        {
            return;
        }

        await IngestAsync(tenantId, ct).ConfigureAwait(false);
        _freshness.CheckedAt[tenantId] = now;
    }
}

/// <summary>When each tenant's policies were last checked; one instance for the whole process. / Cuándo se revisaron por última vez las políticas de cada tenant; una instancia por proceso.</summary>
public sealed class IndexFreshness
{
    internal ConcurrentDictionary<Guid, DateTimeOffset> CheckedAt { get; } = new();
}
