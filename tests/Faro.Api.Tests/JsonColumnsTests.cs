using System.Text.Json;
using System.Text.Json.Serialization;
using Faro.Api.Data;
using Faro.Bookings.Domain;
using Faro.Tenants.Domain;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// The JSON columns keep the exact JSON they had before the source generator (ADR-043): rows already in the database still read, and new rows read back the same.
/// Las columnas JSON mantienen el JSON exacto de antes del generador (ADR-043): las filas que ya están en la base se siguen leyendo y las nuevas se leen igual.
/// </summary>
public class JsonColumnsTests
{
    // The reflection options the DbContext used before. / Las opciones por reflexión que usaba el DbContext antes.
    private static readonly JsonSerializerOptions Before = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Every_stored_type_has_source_generated_metadata()
    {
        foreach (var type in new[] { typeof(CancellationPolicy), typeof(PriceBreakdown), typeof(RefundDecision), typeof(List<DateTimeOffset>), typeof(List<UnblockRecord>), typeof(List<StatusChange>), typeof(Dictionary<DayOfWeek, DailyHours>) })
        {
            FaroJsonContext.Default.GetTypeInfo(type).ShouldNotBeNull(type.Name);
        }
    }

    [Fact]
    public void Opening_hours_status_history_and_refund_serialize_exactly_as_before()
    {
        var hours = new Dictionary<DayOfWeek, DailyHours> { [DayOfWeek.Monday] = new(new TimeOnly(8, 0), new TimeOnly(18, 0)) };
        JsonSerializer.Serialize(hours, FaroDbContext.JsonOptions).ShouldBe(JsonSerializer.Serialize(hours, Before));

        var history = new List<StatusChange> { new(BookingStatus.Confirmed, new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero)) };
        var historyJson = JsonSerializer.Serialize(history, FaroDbContext.JsonOptions);
        historyJson.ShouldBe(JsonSerializer.Serialize(history, Before));
        historyJson.ShouldContain("\"Confirmed\"");
        JsonSerializer.Deserialize<List<StatusChange>>(historyJson, FaroDbContext.JsonOptions)!.ShouldBe(history);

        var refund = new RefundDecision(0.5m, 25m, "BR-05", "half");
        JsonSerializer.Serialize(refund, FaroDbContext.JsonOptions).ShouldBe(JsonSerializer.Serialize(refund, Before));
    }
}
