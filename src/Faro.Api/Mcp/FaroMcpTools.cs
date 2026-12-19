using System.ComponentModel;
using Faro.Api.Contracts;
using Faro.Api.Security;
using Faro.Bookings.Application;
using Faro.Tenants.Domain;
using Faro.Mediation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Faro.Api.Mcp;

/// <summary>
/// Faro as an MCP server (UC-136): the same commands and rules as the REST API, exposed as tools. The tenant and the member come from the token (BR-60, BR-61); the model never chooses them.
/// Faro como servidor MCP (UC-136): los mismos comandos y reglas que la API REST, como herramientas. El tenant y el miembro salen del token; el modelo nunca los elige.
/// </summary>
[McpServerToolType]
internal sealed class FaroMcpTools(ISender mediator, CurrentUser user)
{
    [McpServerTool(Name = "check_availability", ReadOnly = true, Destructive = false, UseStructuredContent = true), Description("Free slots by space type on a local date (read only). / Franjas libres por tipo de espacio en una fecha local (solo lectura).")]
    public async Task<AvailabilityToolResult> CheckAvailabilityAsync(
        [Description("Local date, yyyy-MM-dd")] string date,
        [Description("Duration in minutes, 30 to 480")] int durationMinutes,
        [Description("MeetingRoom, PrivateOffice or PhoneBooth")] string type,
        CancellationToken ct)
    {
        var tenantId = user.TenantId ?? throw new McpException("The token carries no tenant. / El token no tiene tenant.");
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", out var day))
        {
            throw new McpException("Invalid date, use yyyy-MM-dd. / Fecha inválida, usá yyyy-MM-dd.");
        }

        if (!Enum.TryParse<SpaceType>(type, ignoreCase: false, out var spaceType) || !Enum.IsDefined(spaceType))
        {
            throw new McpException("Invalid type. / Tipo inválido.");
        }

        var minutes = Math.Clamp(durationMinutes, 30, 480);
        var result = await mediator.Send(new GetAvailabilityQuery(tenantId, null, spaceType, day, minutes), ct).ConfigureAwait(false);
        return new AvailabilityToolResult(
            result.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            result.DurationMinutes,
            [.. result.Spaces.Select(s => new SpaceSlots(s.SpaceId, s.SpaceName, s.TimeZone, [.. s.Slots.Select(x => new SlotResult(x.Start, x.End))]))]);
    }

    [McpServerTool(Name = "create_booking", ReadOnly = false, Destructive = false, Idempotent = true, UseStructuredContent = true), Description("Creates a PENDING booking for the caller. Has effects: only call it after a human approved exactly these values. / Crea una reserva PENDIENTE para quien llama. Tiene efectos: solo después de que una persona aprobó exactamente estos valores.")]
    public async Task<BookingToolResult> CreateBookingAsync(
        [Description("Space id from check_availability")] Guid spaceId,
        [Description("Start, ISO 8601 with offset")] DateTimeOffset start,
        [Description("End, ISO 8601 with offset")] DateTimeOffset end,
        [Description("Number of attendees")] int attendees,
        [Description("Idempotency key: the same key never creates a second booking")] string idempotencyKey,
        CancellationToken ct)
    {
        var tenantId = user.TenantId ?? throw new McpException("The token carries no tenant. / El token no tiene tenant.");
        var memberId = user.MemberId ?? throw new McpException("Only a member can book through the assistant. / Solo un miembro puede reservar con el asistente.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100)
        {
            throw new McpException("An idempotency key is required. / Falta la clave de idempotencia.");
        }

        var (booking, replayed) = await mediator.Send(new CreateBookingCommand(tenantId, memberId, spaceId, start, end, Math.Clamp(attendees, 1, 500), null, idempotencyKey), ct).ConfigureAwait(false);
        var r = booking.ToResponse();
        return new BookingToolResult(r.Id, r.Status.ToString(), r.Start, r.End, replayed);
    }
}

internal sealed record SlotResult(DateTimeOffset Start, DateTimeOffset End);

internal sealed record SpaceSlots(Guid SpaceId, string SpaceName, string TimeZone, IReadOnlyList<SlotResult> Slots);

internal sealed record AvailabilityToolResult(string Date, int DurationMinutes, IReadOnlyList<SpaceSlots> Spaces);

internal sealed record BookingToolResult(Guid BookingId, string Status, DateTimeOffset Start, DateTimeOffset End, bool Replayed);
