using System.Collections.Concurrent;
using StackExchange.Redis;

namespace Faro.Agent;

/// <summary>
/// Where conversations live between calls (TD-67). Any replica can continue a conversation that another one started; an entry that nobody touches for the lifetime disappears by itself.
/// Dónde viven las conversaciones entre llamadas (TD-67). Cualquier réplica puede continuar una conversación que empezó otra; una entrada que nadie toca durante la vida útil desaparece sola.
/// </summary>
internal interface IConversationStore
{
    Task<string?> GetAsync(string id, CancellationToken ct);

    Task SetAsync(string id, string json, TimeSpan lifetime, CancellationToken ct);
}

/// <summary>One process only: the default for local development and tests. / Un solo proceso: el valor por defecto para desarrollo local y tests.</summary>
internal sealed class InMemoryConversationStore(TimeProvider clock) : IConversationStore
{
    private readonly ConcurrentDictionary<string, (string Json, DateTimeOffset Expires)> _entries = new();

    public Task<string?> GetAsync(string id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var (key, entry) in _entries)
        {
            if (entry.Expires <= now)
            {
                _entries.TryRemove(key, out _);
            }
        }

        return Task.FromResult(_entries.TryGetValue(id, out var found) ? found.Json : null);
    }

    public Task SetAsync(string id, string json, TimeSpan lifetime, CancellationToken ct)
    {
        _entries[id] = (json, clock.GetUtcNow() + lifetime);
        return Task.CompletedTask;
    }
}

/// <summary>Redis: shared by every replica, with the lifetime as the key's expiry. The agent never stores a token, only its hash. / Redis: compartido por todas las réplicas, con la vida útil como expiración de la clave. El agente nunca guarda un token, solo su hash.</summary>
internal sealed class RedisConversationStore(IConnectionMultiplexer redis) : IConversationStore
{
    private static string Key(string id) => "faro:agent:conversation:" + id;

    public async Task<string?> GetAsync(string id, CancellationToken ct) =>
        (string?)await redis.GetDatabase().StringGetAsync(Key(id)).WaitAsync(ct).ConfigureAwait(false);

    public async Task SetAsync(string id, string json, TimeSpan lifetime, CancellationToken ct) =>
        await redis.GetDatabase().StringSetAsync(Key(id), json, lifetime).WaitAsync(ct).ConfigureAwait(false);
}
