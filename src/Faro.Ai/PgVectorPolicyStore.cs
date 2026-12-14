using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector;

namespace Faro.Ai;

/// <summary>
/// PostgreSQL + pgvector store (UC-121): cosine distance with an HNSW index; every query filters by tenant_id (NFR-57). It is a separate database from
/// SQL Server on purpose: the relational model of Faro does not change, this one only adds a vector column.
/// Almacén PostgreSQL + pgvector (UC-121): distancia coseno con índice HNSW; toda consulta filtra por tenant_id (NFR-57). Es una base aparte de
/// SQL Server a propósito: el modelo relacional de Faro no cambia, esta solo agrega una columna vectorial.
/// </summary>
public sealed class PgVectorPolicyStore(NpgsqlDataSource dataSource, IOptions<AiOptions> options) : IPolicyStore
{
    private readonly int _dims = options.Value.EmbeddingDimensions;
    private Task? _init;

    private async Task EnsureAsync()
    {
        var started = _init;
        if (started is null)
        {
            var mine = InitializeAsync(CancellationToken.None);
            started = Interlocked.CompareExchange(ref _init, mine, null) ?? mine;
        }

        try
        {
            await started.ConfigureAwait(false);
        }
        catch (Exception)
        {
            _ = Interlocked.CompareExchange(ref _init, null, started); // retry on the next call / reintentar en la próxima llamada
            throw;
        }
    }

    public async Task InitializeAsync(CancellationToken ct)
    {
        using var conn = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        using (var ext = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector", conn))
        {
            await ext.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        // The dimension comes from validated configuration (an int), never from user input. / La dimensión sale de configuración validada (un int), nunca de la entrada del usuario.
#pragma warning disable CA2100 // only the validated integer dimension is interpolated / solo se interpola la dimensión entera validada
        var ddl = $"""
            CREATE TABLE IF NOT EXISTS policy_chunks (
                id bigserial PRIMARY KEY,
                tenant_id uuid NOT NULL,
                source text NOT NULL,
                ordinal int NOT NULL,
                text text NOT NULL,
                hash text NOT NULL,
                embedding vector({_dims}) NOT NULL,
                UNIQUE (tenant_id, hash));
            CREATE INDEX IF NOT EXISTS ix_policy_chunks_embedding ON policy_chunks USING hnsw (embedding vector_cosine_ops);
            CREATE INDEX IF NOT EXISTS ix_policy_chunks_tenant ON policy_chunks (tenant_id);
            """;
        using var cmd = new NpgsqlCommand(ddl, conn);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        // Types are loaded after the extension exists. / Los tipos se cargan cuando la extensión ya existe.
        await conn.ReloadTypesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> ExistingHashesAsync(Guid tenantId, CancellationToken ct)
    {
        await EnsureAsync().ConfigureAwait(false);
        using var cmd = dataSource.CreateCommand("SELECT hash FROM policy_chunks WHERE tenant_id = $1");
        cmd.Parameters.AddWithValue(tenantId);
        var list = new List<string>();
        using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }

    public async Task<(int Added, int Removed)> SyncAsync(Guid tenantId, IReadOnlyList<(PolicyChunk Chunk, ReadOnlyMemory<float> Embedding)> chunks, CancellationToken ct)
    {
        await EnsureAsync().ConfigureAwait(false);
        using var conn = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        using var tx = await conn.BeginTransactionAsync(ct).ConfigureAwait(false);
        ArgumentNullException.ThrowIfNull(chunks);
        var wanted = chunks.Select(c => c.Chunk.Hash).ToArray();

        int removed;
        using (var del = new NpgsqlCommand("DELETE FROM policy_chunks WHERE tenant_id = $1 AND NOT (hash = ANY($2))", conn, tx))
        {
            del.Parameters.AddWithValue(tenantId);
            del.Parameters.AddWithValue(wanted);
            removed = await del.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        var added = 0;
        foreach (var (chunk, embedding) in chunks)
        {
            if (embedding.IsEmpty)
            {
                continue; // already stored (same hash): no new embedding was computed / ya guardado (mismo hash): no se calculó embedding nuevo
            }

            using var ins = new NpgsqlCommand(
                "INSERT INTO policy_chunks (tenant_id, source, ordinal, text, hash, embedding) VALUES ($1,$2,$3,$4,$5,$6) ON CONFLICT (tenant_id, hash) DO NOTHING", conn, tx);
            ins.Parameters.AddWithValue(tenantId);
            ins.Parameters.AddWithValue(chunk.Source);
            ins.Parameters.AddWithValue(chunk.Ordinal);
            ins.Parameters.AddWithValue(chunk.Text);
            ins.Parameters.AddWithValue(chunk.Hash);
            ins.Parameters.AddWithValue(new Vector(embedding));
            added += await ins.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return (added, removed);
    }

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(Guid tenantId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
    {
        await EnsureAsync().ConfigureAwait(false);
        using var cmd = dataSource.CreateCommand(
            "SELECT source, ordinal, text, 1 - (embedding <=> $2) AS similarity FROM policy_chunks WHERE tenant_id = $1 ORDER BY embedding <=> $2 LIMIT $3");
        cmd.Parameters.AddWithValue(tenantId);
        cmd.Parameters.AddWithValue(new Vector(query));
        cmd.Parameters.AddWithValue(k);
        var list = new List<RetrievedChunk>();
        using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            list.Add(new RetrievedChunk(reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.GetDouble(3)));
        }

        return list;
    }
}
