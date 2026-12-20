using System.Text.Json;
using System.Text.Json.Serialization;
using Faro.Bookings.Domain;
using Faro.Tenants.Domain;

namespace Faro.Api.Data;

/// <summary>
/// System.Text.Json source-generated metadata for the types stored as JSON columns (gaps step 26, ADR-043): no reflection at start for them, same JSON as before (web defaults, enums as strings).
/// The DbContext combines it with the reflection resolver, so a type missing here still works. The generic converters of the DbContext keep one code path for every column.
/// Metadatos de System.Text.Json generados en compilación para los tipos guardados como columnas JSON (gaps paso 26, ADR-043): sin reflexión al arrancar, el mismo JSON de antes
/// (defaults web, enums como texto). El DbContext lo combina con el resolvedor por reflexión, así un tipo que falte acá sigue andando.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CancellationPolicy))]
[JsonSerializable(typeof(PriceBreakdown))]
[JsonSerializable(typeof(RefundDecision))]
[JsonSerializable(typeof(List<DateTimeOffset>))]
[JsonSerializable(typeof(List<UnblockRecord>))]
[JsonSerializable(typeof(List<StatusChange>))]
[JsonSerializable(typeof(Dictionary<DayOfWeek, DailyHours>))]
internal sealed partial class FaroJsonContext : JsonSerializerContext
{
}
