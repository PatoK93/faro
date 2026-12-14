using Microsoft.Extensions.AI;

namespace Faro.Ai;

/// <summary>Turns the policies of a tenant into indexed fragments; re-running it is idempotent by hash (UC-122). / Convierte las políticas de un tenant en fragmentos indexados; repetirlo es idempotente por hash (UC-122).</summary>
public sealed class PolicyIngestor(IPolicySource source, IPolicyStore store, IEmbeddingGenerator<string, Embedding<float>> embeddings)
{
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

    public async Task EnsureIndexedAsync(Guid tenantId, CancellationToken ct)
    {
        if ((await store.ExistingHashesAsync(tenantId, ct).ConfigureAwait(false)).Count == 0)
        {
            await IngestAsync(tenantId, ct).ConfigureAwait(false);
        }
    }
}
