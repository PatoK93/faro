using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using Faro.Api.Contracts;
using Faro.Api.Services;
using Faro.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Faro.Api.Endpoints;

internal static class FaroEndpoints
{
    public static void MapFaro(this IEndpointRouteBuilder app)
    {
        var versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        var v1 = app.MapGroup("/api/v{version:apiVersion}/tenants").WithApiVersionSet(versions).RequireRateLimiting("per-client");

        v1.MapPost("/", async (CreateTenantRequest r, FaroService s, CancellationToken ct) =>
        {
            var t = await s.CreateTenantAsync(r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{t.Id}", t.ToResponse());
        }).WithName("CreateTenant").WithSummary("Create a tenant / Crear un tenant");

        v1.MapGet("/{tenantId:guid}", async (Guid tenantId, FaroService s, CancellationToken ct) => TypedResults.Ok((await s.GetTenantAsync(tenantId, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("GetTenant");

        v1.MapPost("/{tenantId:guid}/locations", async (Guid tenantId, CreateLocationRequest r, FaroService s, CancellationToken ct) =>
        {
            var l = await s.AddLocationAsync(tenantId, r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/locations/{l.Id}", l.ToResponse());
        }).WithName("AddLocation");

        var locations = v1.MapGroup("/{tenantId:guid}/locations");

        locations.MapGet("/", async (Guid tenantId, FaroService s, CancellationToken ct, bool includeInactive = false, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await s.ListLocationsAsync(tenantId, includeInactive, page, pageSize, ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<LocationResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListLocations");

        locations.MapGet("/{locationId:guid}", async (Guid tenantId, Guid locationId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.GetLocationAsync(tenantId, locationId, ct).ConfigureAwait(false)).ToResponse())).WithName("GetLocation");

        locations.MapPut("/{locationId:guid}", async (Guid tenantId, Guid locationId, UpdateLocationRequest r, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.UpdateLocationAsync(tenantId, locationId, r, ct).ConfigureAwait(false)).ToResponse())).WithName("UpdateLocation");

        locations.MapDelete("/{locationId:guid}", async (Guid tenantId, Guid locationId, FaroService s, CancellationToken ct) =>
        {
            await s.DeactivateLocationAsync(tenantId, locationId, ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).WithName("DeactivateLocation").WithSummary("Logical delete / Baja lógica");

        var spaces = v1.MapGroup("/{tenantId:guid}/spaces");

        spaces.MapGet("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.GetSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false)).ToResponse())).WithName("GetSpace");

        spaces.MapPut("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, UpdateSpaceRequest r, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.UpdateSpaceAsync(tenantId, spaceId, r, ct).ConfigureAwait(false)).ToResponse())).WithName("UpdateSpace");

        spaces.MapDelete("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, FaroService s, CancellationToken ct) =>
        {
            await s.DeactivateSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).WithName("DeactivateSpace").WithSummary("Logical delete / Baja lógica");

        v1.MapGet("/{tenantId:guid}/availability", async (
            Guid tenantId,
            FaroService s, CancellationToken ct,
            DateOnly date,
            Guid? spaceId,
            SpaceType? type,
            [Range(30, 480)] int durationMinutes = 60) =>
            TypedResults.Ok(await s.AvailabilityAsync(tenantId, spaceId, type, date, durationMinutes, ct).ConfigureAwait(false)))
            .WithName("Availability")
            .WithSummary("Free slots for a space or a type on a local date / Franjas libres de un espacio o tipo en una fecha local");

        v1.MapPost("/{tenantId:guid}/spaces", async (Guid tenantId, CreateSpaceRequest r, FaroService s, CancellationToken ct) =>
        {
            var sp = await s.AddSpaceAsync(tenantId, r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/spaces/{sp.Id}", sp.ToResponse());
        }).WithName("AddSpace");

        v1.MapGet("/{tenantId:guid}/spaces", async (
            Guid tenantId,
            FaroService s, CancellationToken ct,
            SpaceType? type,
            [Range(1, 500)] int? minCapacity,
            bool includeInactive = false,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await s.ListSpacesAsync(tenantId, type, minCapacity, includeInactive, page, pageSize, ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<SpaceResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListSpaces");

        v1.MapGet("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.GetCancellationPolicyAsync(tenantId, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("GetCancellationPolicy");

        v1.MapPut("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, CancellationPolicyRequest r, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.SetCancellationPolicyAsync(tenantId, r, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("SetCancellationPolicy")
            .WithSummary("Set the refund tiers of the tenant / Definir los tramos de reembolso del tenant");

        v1.MapPost("/{tenantId:guid}/plans", async (Guid tenantId, CreatePlanRequest r, FaroService s, CancellationToken ct) =>
        {
            var p = await s.AddPlanAsync(tenantId, r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/plans/{p.Id}", p.ToResponse());
        }).WithName("AddPlan");

        v1.MapGet("/{tenantId:guid}/plans", async (Guid tenantId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.ListPlansAsync(tenantId, ct).ConfigureAwait(false)).Select(p => p.ToResponse()))).WithName("ListPlans");

        v1.MapPost("/{tenantId:guid}/promo-codes", async (Guid tenantId, CreatePromoCodeRequest r, FaroService s, CancellationToken ct) =>
        {
            var p = await s.AddPromoCodeAsync(tenantId, r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/promo-codes/{p.Code}", p.ToResponse());
        }).WithName("AddPromoCode");

        v1.MapPost("/{tenantId:guid}/members/{memberId:guid}/unblock", async (Guid tenantId, Guid memberId, UnblockMemberRequest r, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.UnblockMemberAsync(tenantId, memberId, r.Reason, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("UnblockMember")
            .WithSummary("Lift a booking block with a recorded reason / Levantar un bloqueo con motivo registrado");

        v1.MapPost("/{tenantId:guid}/members", async (Guid tenantId, CreateMemberRequest r, FaroService s, CancellationToken ct) =>
        {
            var m = await s.AddMemberAsync(tenantId, r, ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/members/{m.Id}", m.ToResponse());
        }).WithName("AddMember");

        var bookings = v1.MapGroup("/{tenantId:guid}/bookings");

        bookings.MapPost("/", async (Guid tenantId, CreateBookingRequest r, FaroService s, CancellationToken ct, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey) =>
        {
            var (booking, replayed) = await s.CreateBookingAsync(tenantId, r, idempotencyKey, ct).ConfigureAwait(false);
            if (replayed)
            {
                http.Response.Headers["Idempotency-Replayed"] = "true";
            }

            return TypedResults.Created($"/api/v1/tenants/{tenantId}/bookings/{booking.Id}", booking);
        }).WithName("CreateBooking").WithSummary("Create a pending booking; optional Idempotency-Key header / Crear reserva pendiente; cabecera Idempotency-Key opcional");

        bookings.MapGet("/", async (
            Guid tenantId,
            FaroService s, CancellationToken ct,
            Guid? memberId,
            BookingStatus? status,
            DateTimeOffset? from,
            DateTimeOffset? to,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await s.ListBookingsAsync(tenantId, memberId, status, from, to, page, pageSize, ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListBookings");

        bookings.MapGet("/{bookingId:guid}", async (Guid tenantId, Guid bookingId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.GetBookingAsync(tenantId, bookingId, ct).ConfigureAwait(false)).ToResponse())).WithName("GetBooking");

        bookings.MapPost("/{bookingId:guid}/confirm", async (Guid tenantId, Guid bookingId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.ConfirmAsync(tenantId, bookingId, ct).ConfigureAwait(false)).ToResponse())).WithName("ConfirmBooking");

        bookings.MapPost("/{bookingId:guid}/check-in", async (Guid tenantId, Guid bookingId, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.CheckInAsync(tenantId, bookingId, ct).ConfigureAwait(false)).ToResponse())).WithName("CheckInBooking");

        bookings.MapPost("/{bookingId:guid}/cancel", async (Guid tenantId, Guid bookingId, CancelBookingRequest r, FaroService s, CancellationToken ct) =>
            TypedResults.Ok((await s.CancelAsync(tenantId, bookingId, r, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("CancelBooking")
            .WithSummary("Cancel and store the refund / Cancelar y guardar el reembolso");

        bookings.MapGet("/{bookingId:guid}/refund-preview", async (
            Guid tenantId, Guid bookingId, FaroService s, CancellationToken ct, CancelBy initiator = CancelBy.Member, OperatorReason? operatorReason = null) =>
            TypedResults.Ok((await s.PreviewRefundAsync(tenantId, bookingId, initiator, operatorReason, ct).ConfigureAwait(false)).ToResponse()))
            .WithName("PreviewRefund")
            .WithSummary("Refund if cancelled now, without cancelling / Reembolso si se cancelara ahora, sin cancelar");
    }
}
