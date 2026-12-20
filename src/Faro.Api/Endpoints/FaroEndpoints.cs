using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using Faro.Api.Contracts;
using Faro.Api.Infrastructure;
using Faro.Api.Security;
using Faro.Api.Services;
using Faro.Mediation;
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
        }).RequireAuthorization(FaroPolicies.Platform).AddEndpointFilter<PlatformAuditFilter>().WithName("CreateTenant").WithSummary("Create a tenant / Crear un tenant");

        // Platform operator surface (BR-63, UC-228): read-only, across tenants, audited. Kept out of the OpenAPI document like the dead-letter admin: no front calls it.
        // Superficie del operador de plataforma (BR-63, UC-228): solo lectura, entre tenants, auditada. Fuera del documento OpenAPI igual que la administración de dead-letter: ningún front la llama.
        app.MapGet("/api/v{version:apiVersion}/platform/tenants", async (ISender mediator, CancellationToken ct, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await mediator.Send(new ListTenantsQuery(page, pageSize), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<TenantSummary>(items, page, pageSize, total));
        }).WithApiVersionSet(versions).RequireRateLimiting("per-client").RequireAuthorization(FaroPolicies.Platform).AddEndpointFilter<PlatformAuditFilter>().ExcludeFromDescription().WithName("ListTenantsAsPlatform");

        v1.MapGet("/{tenantId:guid}", async (Guid tenantId, ISender mediator, CancellationToken ct) => TypedResults.Ok((await mediator.Send(new GetTenantQuery(tenantId), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Tenant).WithName("GetTenant");

        v1.MapPost("/{tenantId:guid}/locations", async (Guid tenantId, CreateLocationRequest r, ISender mediator, CancellationToken ct) =>
        {
            var l = await mediator.Send(new AddLocationCommand(tenantId, r.Name, r.Address, r.TimeZone, r.OpenDays, r.Open, r.Close), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/locations/{l.Id}", l.ToResponse());
        }).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("AddLocation");

        var locations = v1.MapGroup("/{tenantId:guid}/locations");

        locations.MapGet("/", async (Guid tenantId, ISender mediator, CancellationToken ct, bool includeInactive = false, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = await mediator.Send(new ListLocationsQuery(tenantId, includeInactive, page, pageSize), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<LocationResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("ListLocations");

        locations.MapGet("/{locationId:guid}", async (Guid tenantId, Guid locationId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetLocationQuery(tenantId, locationId), ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("GetLocation");

        locations.MapPut("/{locationId:guid}", async (Guid tenantId, Guid locationId, UpdateLocationRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UpdateLocationCommand(tenantId, locationId, r.Name, r.Address, r.OpenDays, r.Open, r.Close), ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("UpdateLocation");

        locations.MapDelete("/{locationId:guid}", async (Guid tenantId, Guid locationId, ISender mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeactivateLocationCommand(tenantId, locationId), ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("DeactivateLocation").WithSummary("Logical delete / Baja lógica");

        var spaces = v1.MapGroup("/{tenantId:guid}/spaces");

        spaces.MapGet("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetSpaceQuery(tenantId, spaceId), ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("GetSpace");

        spaces.MapPut("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, UpdateSpaceRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UpdateSpaceCommand(tenantId, spaceId, r.Name, r.Capacity, r.HourlyRate, r.Attributes), ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("UpdateSpace");

        spaces.MapDelete("/{spaceId:guid}", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeactivateSpaceCommand(tenantId, spaceId), ct).ConfigureAwait(false);
            return TypedResults.NoContent();
        }).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("DeactivateSpace").WithSummary("Logical delete / Baja lógica");

        spaces.MapPost("/{spaceId:guid}/maintenance", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new SetSpaceMaintenanceCommand(tenantId, spaceId, true), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Staff).AddEndpointFilter<EvictCatalogFilter>().WithName("StartSpaceMaintenance")
            .WithSummary("Put the space in maintenance: no new bookings, live ones are marked for relocation (BR-07) / Poner el espacio en mantenimiento: sin reservas nuevas, las vivas quedan marcadas para reubicar (BR-07)");

        spaces.MapDelete("/{spaceId:guid}/maintenance", async (Guid tenantId, Guid spaceId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new SetSpaceMaintenanceCommand(tenantId, spaceId, false), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Staff).AddEndpointFilter<EvictCatalogFilter>().WithName("EndSpaceMaintenance")
            .WithSummary("Back in service; pending relocation marks are cleared (BR-07) / Vuelve al servicio; se limpian las marcas de reubicación pendientes (BR-07)");

        v1.MapGet("/{tenantId:guid}/availability", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            DateOnly date,
            Guid? spaceId,
            SpaceType? type,
            [Range(30, 480)] int durationMinutes = 60) =>
            TypedResults.Ok((await mediator.Send(new GetAvailabilityQuery(tenantId, spaceId, type, date, durationMinutes), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Tenant).WithName("Availability")
            .WithSummary("Free slots for a space or a type on a local date / Franjas libres de un espacio o tipo en una fecha local");

        v1.MapPost("/{tenantId:guid}/spaces", async (Guid tenantId, CreateSpaceRequest r, ISender mediator, CancellationToken ct) =>
        {
            var sp = await mediator.Send(new AddSpaceCommand(tenantId, r.LocationId, r.Name, r.Type, r.Capacity, r.HourlyRate, r.Attributes), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/spaces/{sp.Id}", sp.ToResponse());
        }).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("AddSpace");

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
        }).RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("ListSpaces");

        v1.MapGet("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new GetCancellationPolicyQuery(tenantId), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("GetCancellationPolicy");

        v1.MapPut("/{tenantId:guid}/cancellation-policy", async (Guid tenantId, CancellationPolicyRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new SetCancellationPolicyCommand(tenantId, r.FullRefundBeyondHours, r.PartialRefundFromHours, r.PartialRate), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("SetCancellationPolicy")
            .WithSummary("Set the refund tiers of the tenant / Definir los tramos de reembolso del tenant");

        v1.MapPost("/{tenantId:guid}/plans", async (Guid tenantId, CreatePlanRequest r, ISender mediator, CancellationToken ct) =>
        {
            var p = await mediator.Send(new AddPlanCommand(tenantId, r.Name, r.MonthlyPrice, r.IncludedRoomHours, r.DiscountRate, r.FreeCancellationHours), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/plans/{p.Id}", p.ToResponse());
        }).RequireAuthorization(FaroPolicies.Admin).AddEndpointFilter<EvictCatalogFilter>().WithName("AddPlan");

        v1.MapGet("/{tenantId:guid}/plans", async (Guid tenantId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new ListPlansQuery(tenantId), ct).ConfigureAwait(false)).Select(p => p.ToResponse()))).RequireAuthorization(FaroPolicies.Tenant).CacheOutput(TenantCatalogPolicy.Name).WithName("ListPlans");

        v1.MapPost("/{tenantId:guid}/promo-codes", async (Guid tenantId, CreatePromoCodeRequest r, ISender mediator, CancellationToken ct) =>
        {
            var p = await mediator.Send(new AddPromoCodeCommand(tenantId, r.Code, r.DiscountRate, r.ValidFrom, r.ValidUntil, r.MaxUses), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/promo-codes/{p.Code}", p.ToResponse());
        }).RequireAuthorization(FaroPolicies.Admin).WithName("AddPromoCode");

        v1.MapPost("/{tenantId:guid}/members/{memberId:guid}/unblock", async (Guid tenantId, Guid memberId, UnblockMemberRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new UnblockMemberCommand(tenantId, memberId, r.Reason), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Staff).WithName("UnblockMember")
            .WithSummary("Lift a booking block with a recorded reason / Levantar un bloqueo con motivo registrado");

        v1.MapPost("/{tenantId:guid}/members", async (Guid tenantId, CreateMemberRequest r, ISender mediator, CancellationToken ct) =>
        {
            var m = await mediator.Send(new AddMemberCommand(tenantId, r.Name, r.Email, r.PlanId), ct).ConfigureAwait(false);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/members/{m.Id}", m.ToResponse());
        }).RequireAuthorization(FaroPolicies.Admin).WithName("AddMember");

        var bookings = v1.MapGroup("/{tenantId:guid}/bookings");

        bookings.MapPost("/", async (Guid tenantId, CreateBookingRequest r, ISender mediator, CancellationToken ct, HttpContext http, CurrentUser user, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey) =>
        {
            // A Member books only for themself; staff book for any member of the tenant (BR-60). / Un Member reserva solo para sí; el personal reserva para cualquier miembro del tenant (BR-60).
            if (!user.IsStaff && user.MemberId != r.MemberId)
            {
                throw new AccessDeniedException();
            }

            var (booking, replayed) = await mediator.Send(new CreateBookingCommand(tenantId, r.MemberId, r.SpaceId, r.Start, r.End, r.Attendees, r.PromoCode, idempotencyKey), ct).ConfigureAwait(false);
            if (replayed)
            {
                http.Response.Headers["Idempotency-Replayed"] = "true";
            }

            return TypedResults.Created($"/api/v1/tenants/{tenantId}/bookings/{booking.Id}", booking.ToResponse());
        }).AddEndpointFilter<IdempotencyKeyFilter>().RequireAuthorization(FaroPolicies.Tenant).WithName("CreateBooking").WithSummary("Create a pending booking; optional Idempotency-Key header / Crear reserva pendiente; cabecera Idempotency-Key opcional");

        bookings.MapGet("/", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            CurrentUser user,
            Guid? memberId,
            BookingStatus? status,
            DateTimeOffset? from,
            DateTimeOffset? to,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, 100)] int pageSize = 20,
            bool? needsRelocation = null) =>
        {
            // A Member sees only their own bookings: asking for someone else's is refused, not silently ignored. / Un Member ve solo sus reservas: pedir las de otro se rechaza, no se ignora en silencio.
            if (!user.IsStaff)
            {
                if (memberId is not null && memberId != user.MemberId)
                {
                    throw new AccessDeniedException();
                }

                memberId = user.MemberId ?? throw new AccessDeniedException();
            }

            var (items, total) = await mediator.Send(new ListBookingsQuery(tenantId, memberId, status, from, to, page, pageSize, needsRelocation), ct).ConfigureAwait(false);
            return TypedResults.Ok(new PagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("ListBookings");

        // UC-218: the same listing by keyset cursor (no total, constant cost per slice); page/pageSize stays for the existing screens. / UC-218: el mismo listado por cursor keyset (sin total, costo constante por porción); page/pageSize queda para las pantallas existentes.
        bookings.MapGet("/feed", async (
            Guid tenantId,
            ISender mediator, CancellationToken ct,
            CurrentUser user,
            Guid? memberId,
            BookingStatus? status,
            DateTimeOffset? from,
            DateTimeOffset? to,
            string? cursor,
            [Range(1, 100)] int limit = 20,
            bool? needsRelocation = null) =>
        {
            if (!user.IsStaff)
            {
                if (memberId is not null && memberId != user.MemberId)
                {
                    throw new AccessDeniedException();
                }

                memberId = user.MemberId ?? throw new AccessDeniedException();
            }

            var (items, next) = await mediator.Send(new ListBookingsFeedQuery(tenantId, memberId, status, from, to, limit, cursor, needsRelocation), ct).ConfigureAwait(false);
            return TypedResults.Ok(new CursorPagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], next));
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("ListBookingsFeed").WithSummary("Bookings by keyset cursor / Reservas por cursor keyset");

        bookings.MapGet("/{bookingId:guid}", async (Guid tenantId, Guid bookingId, ISender mediator, CurrentUser user, CancellationToken ct) =>
            TypedResults.Ok((await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Tenant).WithName("GetBooking");

        bookings.MapPost("/{bookingId:guid}/confirm", async (Guid tenantId, Guid bookingId, ISender mediator, CurrentUser user, CancellationToken ct) =>
        {
            await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false);
            return TypedResults.Accepted(
                $"/api/v1/tenants/{tenantId}/bookings/{bookingId}",
                (await mediator.Send(new ConfirmBookingCommand(tenantId, bookingId), ct).ConfigureAwait(false)).ToResponse());
        })
            .RequireAuthorization(FaroPolicies.Tenant).WithName("ConfirmBooking")
            .WithSummary("Request confirmation: starts the payment saga, 202 while the booking is Pending and AwaitingPayment; poll the booking / Pedir la confirmación: inicia la saga de pago, 202 mientras la reserva sigue Pendiente y esperando pago; consultar la reserva");

        bookings.MapGet("/{bookingId:guid}/invoice", async (Guid tenantId, Guid bookingId, ISender mediator, BillingClient billing, CurrentUser user, CancellationToken ct) =>
        {
            await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false); // 404 if it is not this member's booking in this tenant / 404 si no es una reserva de este miembro en este tenant
            var invoice = await billing.GetInvoiceAsync(tenantId, bookingId, ct).ConfigureAwait(false) ?? throw NotFoundException.For("Invoice", bookingId);
            return TypedResults.Ok(invoice);
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("GetBookingInvoice").WithSummary("Invoice of a booking, read from the Billing service over HTTP / Factura de una reserva, leída del servicio de Facturación por HTTP");

        bookings.MapGet("/{bookingId:guid}/credit-note", async (Guid tenantId, Guid bookingId, ISender mediator, BillingClient billing, CurrentUser user, CancellationToken ct) =>
        {
            await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false); // 404 if it is not this member's booking in this tenant / 404 si no es una reserva de este miembro en este tenant
            var note = await billing.GetCreditNoteAsync(tenantId, bookingId, ct).ConfigureAwait(false) ?? throw NotFoundException.For("CreditNote", bookingId);
            return TypedResults.Ok(note);
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("GetBookingCreditNote").WithSummary("Credit note of a cancelled booking with a refund (BR-52), read from the Billing service / Nota de crédito de una reserva cancelada con reembolso (BR-52), leída del servicio de Facturación");

        bookings.MapPost("/{bookingId:guid}/check-in", async (Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new CheckInBookingCommand(tenantId, bookingId), ct).ConfigureAwait(false)).ToResponse())).RequireAuthorization(FaroPolicies.Staff).WithName("CheckInBooking");

        bookings.MapPost("/{bookingId:guid}/cancel", async (Guid tenantId, Guid bookingId, CancelBookingRequest r, ISender mediator, CurrentUser user, CancellationToken ct) =>
        {
            await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false);
            // Who cancels comes from the token, never from the body (UC-74, BR-62). / Quién cancela sale del token, nunca del cuerpo (UC-74, BR-62).
            return TypedResults.Ok((await mediator.Send(new CancelBookingCommand(tenantId, bookingId, r.Reason, Mapping.ToInitiator(user.IsStaff, r.OperatorReason)), ct).ConfigureAwait(false)).ToResponse());
        })
            .RequireAuthorization(FaroPolicies.Tenant).WithName("CancelBooking")
            .WithSummary("Cancel and store the refund / Cancelar y guardar el reembolso");

        v1.MapGet("/{tenantId:guid}/monthly-invoices", async (Guid tenantId, BillingClient billing, CancellationToken ct, [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$")] string? period = null, TimeProvider? clock = null) =>
            TypedResults.Ok(await billing.ListMonthlyAsync(tenantId, period ?? IssueMonthlyFeesHandler.PeriodOf((clock ?? TimeProvider.System).GetUtcNow()), ct).ConfigureAwait(false)))
            .RequireAuthorization(FaroPolicies.Staff).WithName("ListMonthlyInvoices")
            .WithSummary("Monthly plan fee invoices of a period (default: this month), read from the Billing service / Facturas de cuota mensual de un período (por defecto este mes), leídas del servicio de Facturación (BR-58)");

        v1.MapPost("/{tenantId:guid}/monthly-invoices/{invoiceId:guid}/retry", async (Guid tenantId, Guid invoiceId, BillingClient billing, CancellationToken ct) =>
            await billing.RetryMonthlyAsync(tenantId, invoiceId, ct).ConfigureAwait(false) switch
            {
                true => (IResult)TypedResults.StatusCode(StatusCodes.Status202Accepted),
                false => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: "Only a rejected monthly fee can be charged again"),
                null => throw NotFoundException.For("Invoice", invoiceId),
            })
            .RequireAuthorization(FaroPolicies.Staff).WithName("RetryMonthlyInvoice")
            .WithSummary("Charge a rejected monthly fee again with a new idempotency key (UC-216) / Cobrar de nuevo una cuota mensual rechazada con una clave de idempotencia nueva (UC-216)");

        bookings.MapGet("/{bookingId:guid}/relocation-options", async (Guid tenantId, Guid bookingId, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new RelocationOptionsQuery(tenantId, bookingId), ct).ConfigureAwait(false)).Select(x => x.ToResponse())))
            .RequireAuthorization(FaroPolicies.Staff).WithName("RelocationOptions")
            .WithSummary("Spaces a booking marked for relocation can move to (BR-57) / Espacios a los que puede moverse una reserva marcada para reubicar (BR-57)");

        bookings.MapPost("/{bookingId:guid}/relocate", async (Guid tenantId, Guid bookingId, RelocateBookingRequest r, ISender mediator, CancellationToken ct) =>
            TypedResults.Ok((await mediator.Send(new RelocateBookingCommand(tenantId, bookingId, r.SpaceId), ct).ConfigureAwait(false)).ToResponse()))
            .RequireAuthorization(FaroPolicies.Staff).WithName("RelocateBooking")
            .WithSummary("Move a booking marked for relocation to another space (BR-57) / Mover una reserva marcada para reubicar a otro espacio (BR-57)");

        bookings.MapGet("/{bookingId:guid}/refund-preview", async (
            Guid tenantId, Guid bookingId, ISender mediator, CurrentUser user, CancellationToken ct, OperatorReason? operatorReason = null) =>
        {
            await OwnBookingAsync(tenantId, bookingId, mediator, user, ct).ConfigureAwait(false);
            return TypedResults.Ok((await mediator.Send(new PreviewRefundQuery(tenantId, bookingId, Mapping.ToInitiator(user.IsStaff, operatorReason)), ct).ConfigureAwait(false)).ToResponse());
        })
            .RequireAuthorization(FaroPolicies.Tenant).WithName("PreviewRefund")
            .WithSummary("Refund if cancelled now, without cancelling / Reembolso si se cancelara ahora, sin cancelar");
    }

    /// <summary>
    /// The booking, if the caller may touch it: staff see any booking of the tenant; a Member only their own, and another member's booking answers 404 as if it did not exist.
    /// La reserva, si quien llama puede tocarla: el personal ve cualquiera del tenant; un Member solo las suyas, y la reserva de otro miembro responde 404 como si no existiera.
    /// </summary>
    private static async Task<Booking> OwnBookingAsync(Guid tenantId, Guid bookingId, ISender mediator, CurrentUser user, CancellationToken ct)
    {
        var booking = await mediator.Send(new GetBookingQuery(tenantId, bookingId), ct).ConfigureAwait(false);
        return user.IsStaff || user.MemberId == booking.MemberId.Value ? booking : throw NotFoundException.For("Booking", bookingId);
    }
}
