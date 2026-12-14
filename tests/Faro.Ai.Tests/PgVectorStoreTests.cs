using Faro.Ai;
using Microsoft.Extensions.Options;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Faro.Ai.Tests;

/// <summary>UC-121 against a real PostgreSQL with pgvector (Testcontainers, image pinned). / UC-121 contra un PostgreSQL real con pgvector (Testcontainers, imagen fijada).</summary>
public sealed class PgVectorStoreTests : IAsyncLifetime
{
    private const int Dims = 8;
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
    private PgVectorPolicyStore _store = null!;
    private NpgsqlDataSource _ds = null!;

    public async ValueTask InitializeAsync()
    {
        await _pg.StartAsync();
        var b = new NpgsqlDataSourceBuilder(_pg.GetConnectionString());
        b.UseVector();
        _ds = b.Build();
        _store = new PgVectorPolicyStore(_ds, Options.Create(new AiOptions { EmbeddingDimensions = Dims }));
    }

    public async ValueTask DisposeAsync()
    {
        await _ds.DisposeAsync();
        await _pg.DisposeAsync();
    }

    private static (PolicyChunk, ReadOnlyMemory<float>) Item(Guid t, string source, string text) =>
        (new PolicyChunk(t, source, 0, text, Chunker.Hash(source, 0, text)), FakeEmbeddingGenerator.Embed(text, Dims));

    [Fact]
    public async Task Stores_searches_by_cosine_filters_by_tenant_and_syncs_by_hash()
    {
        var ct = TestContext.Current.CancellationToken;
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await _store.SyncAsync(a, [Item(a, "cancel", "reembolso cancelar horas anticipación"), Item(a, "plans", "plan flex precio mensual")], ct);
        await _store.SyncAsync(b, [Item(b, "cancel", "reembolso cancelar horas anticipación")], ct);

        var q = FakeEmbeddingGenerator.Embed("reembolso al cancelar", Dims);
        var hits = await _store.SearchAsync(a, q, 5, ct);
        hits.Select(h => h.Source).ShouldBe(["cancel", "plans"]);
        hits[0].Similarity.ShouldBeGreaterThan(hits[1].Similarity);
        (await _store.SearchAsync(b, q, 5, ct)).ShouldHaveSingleItem();
        (await _store.SearchAsync(Guid.NewGuid(), q, 5, ct)).ShouldBeEmpty();

        // Idempotent by hash; drops what is no longer wanted; the existing row travels with an empty vector. / Idempotente por hash; borra lo que ya no se pide.
        var keep = Item(a, "cancel", "reembolso cancelar horas anticipación");
        var result = await _store.SyncAsync(a, [(keep.Item1, ReadOnlyMemory<float>.Empty)], ct);
        result.ShouldBe((0, 1));
        (await _store.ExistingHashesAsync(a, ct)).ShouldHaveSingleItem();
    }
}
