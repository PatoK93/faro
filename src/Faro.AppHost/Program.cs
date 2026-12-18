// Faro.AppHost (step 25, ADR-025): Aspire for LOCAL DEVELOPMENT only. One command starts SQL Server, Redis, the API, the gateway and the agent with a dashboard of logs, traces and metrics.
// It does not replace Compose, Helm or kind: those stay the way Faro is deployed. The payment saga needs the Service Bus emulator, so for the whole system use Compose.
// Faro.AppHost (paso 25, ADR-025): Aspire SOLO PARA DESARROLLO LOCAL. Un comando levanta SQL Server, Redis, la API, el gateway y el agente con un panel de logs, trazas y métricas.
// No reemplaza a Compose, Helm ni kind: esos siguen siendo cómo se despliega Faro. La saga de pago necesita el emulador de Service Bus, así que para el sistema completo se usa Compose.
var builder = DistributedApplication.CreateBuilder(args);

var sql = builder.AddSqlServer("sql").WithLifetime(ContainerLifetime.Session);
var faroDb = sql.AddDatabase("Faro"); // the API reads ConnectionStrings:Faro / la API lee ConnectionStrings:Faro
// A plain container instead of Aspire.Hosting.Redis: that package needs a newer StackExchange.Redis than the API uses, and this host is not worth changing the API for. / Un contenedor simple en lugar de Aspire.Hosting.Redis: ese paquete pide un StackExchange.Redis más nuevo que el de la API, y este host no justifica cambiar la API.
var redis = builder.AddContainer("redis", "redis", "7").WithEndpoint(targetPort: 6379, name: "tcp").WithLifetime(ContainerLifetime.Session);

var redisTcp = redis.GetEndpoint("tcp");

var api = builder.AddDotnetProject("api", "../Faro.Api/Faro.Api.csproj")
    .WithReference(faroDb).WaitFor(faroDb)
    .WithEnvironment("Redis__Enabled", "true")
    .WithEnvironment("Redis__ConnectionString", ReferenceExpression.Create($"{redisTcp.Property(EndpointProperty.Host)}:{redisTcp.Property(EndpointProperty.Port)},abortConnect=false"))
    .WaitFor(redis)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("Seed__Enabled", "true")
    .WithEnvironment("Messaging__Transport", "InMemory") // no broker here; the saga with Billing runs in Compose / sin broker acá; la saga con Facturación corre en Compose
    .WithEnvironment("Ai__Enabled", "false")
    .WithEnvironment("Gateway__TrustForwardedHeaders", "true")
    .WithHttpHealthCheck("/health/ready");

var gateway = builder.AddDotnetProject("gateway", "../Faro.Gateway/Faro.Gateway.csproj")
    .WithEnvironment("ReverseProxy__Clusters__api__Destinations__d1__Address", api.GetEndpoint("http"))
    .WithExternalHttpEndpoints()
    .WaitFor(api);

builder.AddDotnetProject("agent", "../../services/faro-agent/Faro.Agent.csproj")
    .WithEnvironment("Faro__McpUrl", ReferenceExpression.Create($"{gateway.GetEndpoint("http")}/mcp"))
    .WaitFor(gateway);

await builder.Build().RunAsync().ConfigureAwait(false);
