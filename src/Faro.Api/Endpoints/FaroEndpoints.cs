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

        v1.MapPost("/", (CreateTenantRequest r, FaroService s) =>
        {
            var t = s.CreateTenant(r);
            return TypedResults.Created($"/api/v1/tenants/{t.Id}", t.ToResponse());
        }).WithName("CreateTenant").WithSummary("Create a tenant / Crear un tenant");

        v1.MapGet("/{tenantId:guid}", (Guid tenantId, FaroService s) => TypedResults.Ok(s.GetTenant(tenantId).ToResponse()))
            .WithName("GetTenant");

        v1.MapPost("/{tenantId:guid}/locations", (Guid tenantId, CreateLocationRequest r, FaroService s) =>
        {
            var l = s.AddLocation(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/locations/{l.Id}", l.ToResponse());
        }).WithName("AddLocation");

        var locations = v1.MapGroup("/{tenantId:guid}/locations");

        locations.MapGet("/", (Guid tenantId, FaroService s, bool includeInactive = false, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = s.ListLocations(tenantId, includeInactive, page, pageSize);
            return TypedResults.Ok(new PagedResult<LocationResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListLocations");

        locations.MapGet("/{locationId:guid}", (Guid tenantId, Guid locationId, FaroService s) =>
            TypedResults.Ok(s.GetLocation(tenantId, locationId).ToResponse())).WithName("GetLocation");

        locations.MapPut("/{locationId:guid}", (Guid tenantId, Guid locationId, UpdateLocationRequest r, FaroService s) =>
            TypedResults.Ok(s.UpdateLocation(tenantId, locationId, r).ToResponse())).WithName("UpdateLocation");

        locations.MapDelete("/{locationId:guid}", (Guid tenantId, Guid locationId, FaroService s) =>
        {
            s.DeactivateLocation(tenantId, locationId);
            return TypedResults.NoContent();
        }).WithName("DeactivateLocation").WithSummary("Logical delete / Baja lógica");

        var spaces = v1.MapGroup("/{tenantId:guid}/spaces");

        spaces.MapGet("/{spaceId:guid}", (Guid tenantId, Guid spaceId, FaroService s) =>
            TypedResults.Ok(s.GetSpace(tenantId, spaceId).ToResponse())).WithName("GetSpace");

        spaces.MapPut("/{spaceId:guid}", (Guid tenantId, Guid spaceId, UpdateSpaceRequest r, FaroService s) =>
            TypedResults.Ok(s.UpdateSpace(tenantId, spaceId, r).ToResponse())).WithName("UpdateSpace");

        spaces.MapDelete("/{spaceId:guid}", (Guid tenantId, Guid spaceId, FaroService s) =>
        {
            s.DeactivateSpace(tenantId, spaceId);
            return TypedResults.NoContent();
        }).WithName("DeactivateSpace").WithSummary("Logical delete / Baja lógica");

        v1.MapGet("/{tenantId:guid}/availability", (
            Guid tenantId,
            FaroService s,
            DateOnly date,
            Guid? spaceId,
            SpaceType? type,
            [Range(30, 480)] int durationMinutes = 60) =>
            TypedResults.Ok(s.Availability(tenantId, spaceId, type, date, durationMinutes)))
            .WithName("Availability")
            .WithSummary("Free slots for a space or a type on a local date / Franjas libres de un espacio o tipo en una fecha local");

        v1.MapPost("/{tenantId:guid}/spaces", (Guid tenantId, CreateSpaceRequest r, FaroService s) =>
        {
            var sp = s.AddSpace(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/spaces/{sp.Id}", sp.ToResponse());
        }).WithName("AddSpace");

        v1.MapGet("/{tenantId:guid}/spaces", (
            Guid tenantId,
            FaroService s,
            SpaceType? type,
            [Range(1, 500)] int? minCapacity,
            bool includeInactive = false,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = s.ListSpaces(tenantId, type, minCapacity, includeInactive, page, pageSize);
            return TypedResults.Ok(new PagedResult<SpaceResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListSpaces");

        v1.MapGet("/{tenantId:guid}/cancellation-policy", (Guid tenantId, FaroService s) =>
            TypedResults.Ok(s.GetCancellationPolicy(tenantId).ToResponse()))
            .WithName("GetCancellationPolicy");

        v1.MapPut("/{tenantId:guid}/cancellation-policy", (Guid tenantId, CancellationPolicyRequest r, FaroService s) =>
            TypedResults.Ok(s.SetCancellationPolicy(tenantId, r).ToResponse()))
            .WithName("SetCancellationPolicy")
            .WithSummary("Set the refund tiers of the tenant / Definir los tramos de reembolso del tenant");

        v1.MapPost("/{tenantId:guid}/plans", (Guid tenantId, CreatePlanRequest r, FaroService s) =>
        {
            var p = s.AddPlan(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/plans/{p.Id}", p.ToResponse());
        }).WithName("AddPlan");

        v1.MapGet("/{tenantId:guid}/plans", (Guid tenantId, FaroService s) =>
            TypedResults.Ok(s.ListPlans(tenantId).Select(p => p.ToResponse()))).WithName("ListPlans");

        v1.MapPost("/{tenantId:guid}/promo-codes", (Guid tenantId, CreatePromoCodeRequest r, FaroService s) =>
        {
            var p = s.AddPromoCode(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/promo-codes/{p.Code}", p.ToResponse());
        }).WithName("AddPromoCode");

        v1.MapPost("/{tenantId:guid}/members/{memberId:guid}/unblock", (Guid tenantId, Guid memberId, UnblockMemberRequest r, FaroService s) =>
            TypedResults.Ok(s.UnblockMember(tenantId, memberId, r.Reason).ToResponse()))
            .WithName("UnblockMember")
            .WithSummary("Lift a booking block with a recorded reason / Levantar un bloqueo con motivo registrado");

        v1.MapPost("/{tenantId:guid}/members", (Guid tenantId, CreateMemberRequest r, FaroService s) =>
        {
            var m = s.AddMember(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/members/{m.Id}", m.ToResponse());
        }).WithName("AddMember");

        var bookings = v1.MapGroup("/{tenantId:guid}/bookings");

        bookings.MapPost("/", (Guid tenantId, CreateBookingRequest r, FaroService s, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey) =>
        {
            var (booking, replayed) = s.CreateBooking(tenantId, r, idempotencyKey);
            if (replayed)
            {
                http.Response.Headers["Idempotency-Replayed"] = "true";
            }

            return TypedResults.Created($"/api/v1/tenants/{tenantId}/bookings/{booking.Id}", booking);
        }).WithName("CreateBooking").WithSummary("Create a pending booking; optional Idempotency-Key header / Crear reserva pendiente; cabecera Idempotency-Key opcional");

        bookings.MapGet("/", (
            Guid tenantId,
            FaroService s,
            Guid? memberId,
            BookingStatus? status,
            DateTimeOffset? from,
            DateTimeOffset? to,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = s.ListBookings(tenantId, memberId, status, from, to, page, pageSize);
            return TypedResults.Ok(new PagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListBookings");

        bookings.MapGet("/{bookingId:guid}", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.GetBooking(tenantId, bookingId).ToResponse())).WithName("GetBooking");

        bookings.MapPost("/{bookingId:guid}/confirm", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.Confirm(tenantId, bookingId).ToResponse())).WithName("ConfirmBooking");

        bookings.MapPost("/{bookingId:guid}/check-in", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.CheckIn(tenantId, bookingId).ToResponse())).WithName("CheckInBooking");

        bookings.MapPost("/{bookingId:guid}/cancel", (Guid tenantId, Guid bookingId, CancelBookingRequest r, FaroService s) =>
            TypedResults.Ok(s.Cancel(tenantId, bookingId, r).ToResponse()))
            .WithName("CancelBooking")
            .WithSummary("Cancel and store the refund / Cancelar y guardar el reembolso");

        bookings.MapGet("/{bookingId:guid}/refund-preview", (
            Guid tenantId, Guid bookingId, FaroService s, CancelBy initiator = CancelBy.Member, OperatorReason? operatorReason = null) =>
            TypedResults.Ok(s.PreviewRefund(tenantId, bookingId, initiator, operatorReason).ToResponse()))
            .WithName("PreviewRefund")
            .WithSummary("Refund if cancelled now, without cancelling / Reembolso si se cancelara ahora, sin cancelar");
    }
}
