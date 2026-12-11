using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using Faro.Api.Contracts;
using Faro.Api.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Faro.Api.Endpoints;

internal static class FaroEndpoints
{
    public static void MapFaro(this IEndpointRouteBuilder app)
    {
        var versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        var v1 = app.MapGroup("/api/v{version:apiVersion}/tenants").WithApiVersionSet(versions).RequireRateLimiting("per-client");

        v1.MapPost("/", async (CreateTenantRequest r, ISender mediator, CancellationToken ct) =>
        {
            var t = await mediator.Send(new CreateTenantCommand(r.Name, r.Currency, r.VatRate, r.CleaningBufferMinutes), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{t.Id}", t.ToResponse());
        }).WithName("CreateTenant").WithSummary("Create a tenant / Crear un tenant");

        v1.MapGet("/{tenantId:guid}", async (Guid tenantId, ISender mediator, CancellationToken ct) => TypedResults.Ok((await mediator.Send(new GetTenantQuery(tenantId), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("GetTenant");

        v1.MapPost("/{tenantId:guid}/locations", async (Guid tenantId, CreateLocationRequest r, ISender mediator, CancellationToken ct) =>
        {
            var l = await mediator.Send(new AddLocationCommand(tenantId, r.Name, r.Address, r.TimeZone, r.OpenDays, r.Open, r.Close), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/locations/{l.Id}", l.ToResponse());
        }).WithName("AddLocation");

        var locations = v1.MapGroup("/{tenantId:guid}/locations");

        locations.MapGet("/", async (Guid tenantId, ISender mediator, CancellationToken ct, bool includeInactive = false, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await mediator.Send(new ListLocationsQuery(tenantId, includeInactive, page, pageSize), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<LocationResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListLocations");

        locations.MapGet("/{locationId:guid}", async (Guid tenantId, Guid locationId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetLocationQuery(tenantId, locationId), ct).ConfigureAwait(false)).ToResponse())).WithName("GetLocation");

        locations.MapPut("/{locationId:guid}", async (Guid tenantId, Guid locationId, UpdateLocationRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UpdateLocationCommand(tenantId, locationId, r.Name, r.Address, r.OpenDays, r.Open, r.Close), ct).ConfigureAwait(false)).ToResponse())).WithName("UpdateLocation");

        locations.MapDelete("/{locationId:guid}", async (Guid tenantId, Guid locationId, ISender mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeactivateLocationCommand(tenantId, locationId), ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).WithName("DeactivateLocation").WithSummary("Logical delete / Baja lógica");

        var spaces = v1.MapGroup("/{tenantId:guid}/spaces");

        spaces.MapGet("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetSpaceQuery(tenantId, spaceId), ct).ConfigureAwait(false)).ToResponse())).WithName("GetSpace");

        spaces.MapPut("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, UpdateSpaceRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UpdateSpaceCommand(tenantId, spaceId, r.Name, r.Capacity, r.HourlyRate, r.Attributes), ct).ConfigureAwait(false)).ToResponse())).WithName("UpdateSpace");

        spaces.MapDelete("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeactivateSpaceCommand(tenantId, spaceId), ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).WithName("DeactivateSpace").WithSummary("Logical delete / Baja lógica");

        v1.MapGet("/{tenantId:guid}/availability", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            DateOnly date,
            Guid? spaceId,
            SpaceType? type,
            [Range(30, 480)] int durationMinutes = 60) =>
            TypedResults.Ok((await mediator.Send(new GetAvailabilityQuery(tenantId, spaceId, type, date, durationMinutes), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("Availability")
            .WithSummary("Free slots for a space or a type on a local date / Franjas libres de un espacio o tipo en una fecha local");

        v1.MapPost("/{tenantId:guid}/spaces", async (Guid tenantId, CreateSpaceRequest r, ISender mediator, CancellationToken ct) =>
        {
            var sp = await mediator.Send(new AddSpaceCommand(tenantId, r.LocationId, r.Name, r.Type, r.Capacity, r.HourlyRate, r.Attributes), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/spaces/{sp.Id}", sp.ToResponse());
        }).WithName("AddSpace");

        v1.MapGet("/{tenantId:guid}/spaces", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            SpaceType? type,
            [Range(1, 500)] int? minCapacity,
            bool includeInactive = false,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await mediator.Send(new ListSpacesQuery(tenantId, type, minCapacity, includeInactive, page, pageSize), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<SpaceResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListSpaces");

        v1.MapGet("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetCancellationPolicyQuery(tenantId), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("GetCancellationPolicy");

        v1.MapPut("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, CancellationPolicyRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new SetCancellationPolicyCommand(tenantId, r.FullRefundBeyondHours, r.PartialRefundFromHours, r.PartialRate), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("SetCancellationPolicy")
            .WithSummary("Set the refund tiers of the tenant / Definir los tramos de reembolso del tenant");

        v1.MapPost("/{tenantId:guid}/plans", async (Guid tenantId, CreatePlanRequest r, ISender mediator, CancellationToken ct) =>
        {
            var p = await mediator.Send(new AddPlanCommand(tenantId, r.Name, r.MonthlyPrice, r.IncludedRoomHours, r.DiscountRate, r.FreeCancellationHours), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/plans/{p.Id}", p.ToResponse());
        }).WithName("AddPlan");

        v1.MapGet("/{tenantId:guid}/plans", async (Guid tenantId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new ListPlansQuery(tenantId), ct).ConfigureAwait(false)).Select(p => p.ToResponse()))).WithName("ListPlans");

        v1.MapPost("/{tenantId:guid}/promo-codes", async (Guid tenantId, CreatePromoCodeRequest r, ISender mediator, CancellationToken ct) =>
        {
            var p = await mediator.Send(new AddPromoCodeCommand(tenantId, r.Code, r.DiscountRate, r.ValidFrom, r.ValidUntil, r.MaxUses), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/promo-codes/{p.Code}", p.ToResponse());
        }).WithName("AddPromoCode");

        v1.MapPost("/{tenantId:guid}/members/{memberId:guid}/unblock", async (Guid tenantId, Guid memberId, UnblockMemberRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UnblockMemberCommand(tenantId, memberId, r.Reason), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("UnblockMember")
            .WithSummary("Lift a booking block with a recorded reason / Levantar un bloqueo con motivo registrado");

        v1.MapPost("/{tenantId:guid}/members", async (Guid tenantId, CreateMemberRequest r, ISender mediator, CancellationToken ct) =>
        {
            var m = await mediator.Send(new AddMemberCommand(tenantId, r.Name, r.Email, r.PlanId), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/members/{m.Id}", m.ToResponse());
        }).WithName("AddMember");

        var bookings = v1.MapGroup("/{tenantId:guid}/bookings");

        bookings.MapPost("/", async (Guid tenantId, CreateBookingRequest r, ISender mediator, CancellationToken ct, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey) =>
        {
            var (booking, replayed) = await mediator.Send(new CreateBookingCommand(tenantId, r.MemberId, r.SpaceId, r.Start, r.End, r.Attendees, r.PromoCode, idempotencyKey), ct).ConfigureAwait(false);
            if (replayed)
            {
                http.Response.Headers["Idempotency-Replayed"] = "true";
            }

            return TypedResults.Created($"/api/v1/tenants/{tenantId}/bookings/{booking.Id}", booking.ToResponse());
        }).WithName("CreateBooking").WithSummary("Create a pending booking; optional Idempotency-Key header / Crear reserva pendiente; cabecera Idempotency-Key opcional");

        bookings.MapGet("/", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            Guid? memberId,
            BookingStatus? status,
            DateTimeOffset? from,
            DateTimeOffset? to,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await mediator.Send(new ListBookingsQuery(tenantId, memberId, status, from, to, page, pageSize), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListBookings");

        bookings.MapGet("/{bookingId:guid}", async (Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetBookingQuery(tenantId, bookingId), ct).ConfigureAwait(false)).ToResponse())).WithName("GetBooking");

        bookings.MapPost("/{bookingId:guid}/confirm", async (Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct) =>
            TypedResults.Accepted(
                $"/api/v1/tenants/{tenantId}/bookings/{bookingId}",
                (await mediator.Send(new ConfirmBookingCommand(tenantId, bookingId), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("ConfirmBooking")
            .WithSummary("Request confirmation: starts the payment saga, 202 while the booking is Pending and AwaitingPayment; poll the booking / Pedir la confirmación: inicia la saga de pago, 202 mientras la reserva sigue Pendiente y esperando pago; consultar la reserva");

        bookings.MapGet("/{bookingId:guid}/invoice", async (Guid tenantId, Guid bookingId, ISender mediator, BillingClient billing, CancellationToken ct) =>
        {
            await mediator.Send(new GetBookingQuery(tenantId, bookingId), ct).ConfigureAwait(false); // 404 if it is not this tenant's booking / 404 si no es una reserva de este tenant
            var invoice = await billing.GetInvoiceAsync(tenantId, bookingId, ct).ConfigureAwait(false) ?? throw NotFoundException.For("Invoice", bookingId);
            return TypedResults.Ok(invoice);
        }).WithName("GetBookingInvoice").WithSummary("Invoice of a booking, read from the Billing service over HTTP / Factura de una reserva, leída del servicio de Facturación por HTTP");

        bookings.MapPost("/{bookingId:guid}/check-in", async (Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new CheckInBookingCommand(tenantId, bookingId), ct).ConfigureAwait(false)).ToResponse())).WithName("CheckInBooking");

        bookings.MapPost("/{bookingId:guid}/cancel", async (Guid tenantId, Guid bookingId, CancelBookingRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new CancelBookingCommand(tenantId, bookingId, r.Reason, Mapping.ToInitiator(r.Initiator, r.OperatorReason)), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("CancelBooking")
            .WithSummary("Cancel and store the refund / Cancelar y guardar el reembolso");

        bookings.MapGet("/{bookingId:guid}/refund-preview", async (
            Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct, CancelBy initiator = CancelBy.Member, OperatorReason? operatorReason = null) =>
            TypedResults.Ok((await mediator.Send(new PreviewRefundQuery(tenantId, bookingId, Mapping.ToInitiator(initiator, operatorReason)), ct).ConfigureAwait(false)).ToResponse()))
            .WithName("PreviewRefund")
            .WithSummary("Refund if cancelled now, without cancelling / Reembolso si se cancelara ahora, sin cancelar");
    }
}
