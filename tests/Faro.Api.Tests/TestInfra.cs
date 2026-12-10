using System.Diagnostics.CodeAnalysis;
using Testcontainers.MsSql;
using Testcontainers.Redis;

namespace Faro.Api.Tests;

/// <summary>
/// Where the integration tests get SQL Server and Redis (NFR-17). Order: FARO_TEST_SQL / FARO_TEST_REDIS if set (CI or
/// manual override); else throwaway Testcontainers if Docker answers; else the local SQL Server (Windows login) and
/// Redis on 127.0.0.1. One pair per test run; each test class still gets its own database.
/// De dónde sacan SQL Server y Redis las pruebas de integración (NFR-17). Orden: FARO_TEST_SQL / FARO_TEST_REDIS si
/// existen (CI u override manual); si no, Testcontainers descartables si Docker responde; si no, el SQL Server local
/// (login de Windows) y Redis en 127.0.0.1. Un par por corrida; cada clase de prueba sigue teniendo su base.
/// </summary>
internal static class TestInfra
{
    private const string LocalSql = "Server=localhost;Integrated Security=true;TrustServerCertificate=true";
    private const string LocalRedis = "127.0.0.1:6379";

    private static readonly Lazy<Infra> Shared = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string SqlServer => Shared.Value.Sql;

    public static string Redis => Shared.Value.RedisEndpoint;

    /// <summary>"container", "env" or "local". / "container", "env" o "local".</summary>
    public static string Source => Shared.Value.Source;

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Containers live for the whole test run and are disposed on process exit. / Los contenedores viven toda la corrida y se liberan al salir.")]
    private static Infra Start()
    {
        var sqlEnv = Environment.GetEnvironmentVariable("FARO_TEST_SQL");
        var redisEnv = Environment.GetEnvironmentVariable("FARO_TEST_REDIS");
        if (!string.IsNullOrWhiteSpace(sqlEnv))
        {
            return new Infra(sqlEnv, redisEnv ?? LocalRedis, "env");
        }

        if (Environment.GetEnvironmentVariable("FARO_TEST_NO_DOCKER") != "1")
        {
            try
            {
                var sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
                var redis = new RedisBuilder("redis:7").Build();
                Task.WaitAll(sql.StartAsync(), redis.StartAsync());
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                {
                    sql.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    redis.DisposeAsync().AsTask().GetAwaiter().GetResult();
                };
                return new Infra(
                    sql.GetConnectionString() + ";TrustServerCertificate=true",
                    $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}",
                    "container");
            }
            #pragma warning disable CA1031 // Any container failure means "no Docker": fall back to local. / Cualquier falla del contenedor equivale a "sin Docker": se usa lo local.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Console.WriteLine($"[TestInfra] Docker unavailable, using local SQL/Redis: {ex.GetBaseException().Message}");
            }
        }

        return new Infra(LocalSql, redisEnv ?? LocalRedis, "local");
    }

    private sealed record Infra(string Sql, string RedisEndpoint, string Source);
}
