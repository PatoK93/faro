using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using Faro.Api.Contracts;
using Faro.Api.Services;
using Faro.Domain;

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

        v1.MapPost("/{tenantId:guid}/spaces", (Guid tenantId, CreateSpaceRequest r, FaroService s) =>
        {
            var sp = s.AddSpace(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/spaces/{sp.Id}", sp.ToResponse());
        }).WithName("AddSpace");

        v1.MapGet("/{tenantId:guid}/spaces", (Guid tenantId, FaroService s, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = s.ListSpaces(tenantId, page, pageSize);
            return TypedResults.Ok(new PagedResult<SpaceResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListSpaces");

        v1.MapPost("/{tenantId:guid}/members", (Guid tenantId, CreateMemberRequest r, FaroService s) =>
        {
            var m = s.AddMember(tenantId, r);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/members/{m.Id}", m.ToResponse());
        }).WithName("AddMember");

        var bookings = v1.MapGroup("/{tenantId:guid}/bookings");

        bookings.MapPost("/", (Guid tenantId, CreateBookingRequest r, FaroService s, HttpContext http) =>
        {
            var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var (booking, replayed) = s.CreateBooking(tenantId, r, key);
            if (replayed)
            {
                http.Response.Headers["Idempotency-Replayed"] = "true";
            }

            return TypedResults.Created($"/api/v1/tenants/{tenantId}/bookings/{booking.Id}", booking);
        }).WithName("CreateBooking").WithSummary("Create a pending booking; optional Idempotency-Key header / Crear reserva pendiente; cabecera Idempotency-Key opcional");

        bookings.MapGet("/", (Guid tenantId, FaroService s, BookingStatus? status, [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 20) =>
        {
            var (items, total) = s.ListBookings(tenantId, status, page, pageSize);
            return TypedResults.Ok(new PagedResult<BookingResponse>([.. items.Select(x => x.ToResponse())], page, pageSize, total));
        }).WithName("ListBookings");

        bookings.MapGet("/{bookingId:guid}", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.GetBooking(tenantId, bookingId).ToResponse())).WithName("GetBooking");

        bookings.MapPost("/{bookingId:guid}/confirm", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.Confirm(tenantId, bookingId).ToResponse())).WithName("ConfirmBooking");

        bookings.MapPost("/{bookingId:guid}/check-in", (Guid tenantId, Guid bookingId, FaroService s) =>
            TypedResults.Ok(s.CheckIn(tenantId, bookingId).ToResponse())).WithName("CheckInBooking");

        bookings.MapPost("/{bookingId:guid}/cancel", (Guid tenantId, Guid bookingId, CancelBookingRequest r, FaroService s) =>
            TypedResults.Ok(s.Cancel(tenantId, bookingId, r.Reason).ToResponse())).WithName("CancelBooking");
    }
}
