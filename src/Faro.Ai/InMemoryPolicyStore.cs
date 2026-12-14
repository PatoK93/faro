using System.Collections.Concurrent;
using System.Numerics.Tensors;

namespace Faro.Ai;

/// <summary>Store in memory for tests and for running without PostgreSQL; same contract, same tenant filter. / Almacén en memoria para tests y para correr sin PostgreSQL; mismo contrato, mismo filtro por tenant.</summary>
public sealed class InMemoryPolicyStore : IPolicyStore
{
    private readonly ConcurrentDictionary<Guid, List<(PolicyChunk Chunk, float[] Embedding)>> _data = new();
    private readonly object _gate = new();

    public Task InitializeAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<(int Added, int Removed)> SyncAsync(Guid tenantId, IReadOnlyList<(PolicyChunk Chunk, ReadOnlyMemory<float> Embedding)> chunks, CancellationToken ct)
    {
        lock (_gate)
        {
            var current = _data.GetOrAdd(tenantId, _ => []);
            var wanted = chunks.Select(c => c.Chunk.Hash).ToHashSet(StringComparer.Ordinal);
            var removed = current.RemoveAll(c => !wanted.Contains(c.Chunk.Hash));
            var have = current.Select(c => c.Chunk.Hash).ToHashSet(StringComparer.Ordinal);
            var added = 0;
            foreach (var (chunk, embedding) in chunks.Where(c => !have.Contains(c.Chunk.Hash)))
            {
                current.Add((chunk, embedding.ToArray()));
                added++;
            }

            return Task.FromResult((added, removed));
        }
    }

    public Task<IReadOnlyList<string>> ExistingHashesAsync(Guid tenantId, CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<string> hashes = _data.TryGetValue(tenantId, out var l) ? l.Select(c => c.Chunk.Hash).ToList() : [];
            return Task.FromResult(hashes);
        }
    }

    public Task<IReadOnlyList<RetrievedChunk>> SearchAsync(Guid tenantId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_data.TryGetValue(tenantId, out var list))
            {
                return Task.FromResult<IReadOnlyList<RetrievedChunk>>([]);
            }

            IReadOnlyList<RetrievedChunk> found = list
                .Select(c => new RetrievedChunk(c.Chunk.Source, c.Chunk.Ordinal, c.Chunk.Text, TensorPrimitives.CosineSimilarity(query.Span, c.Embedding)))
                .OrderByDescending(r => r.Similarity)
                .Take(k)
                .ToList();
            return Task.FromResult(found);
        }
    }
}
