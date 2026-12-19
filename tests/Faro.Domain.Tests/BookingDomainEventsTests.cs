using Shouldly;

namespace Faro.Domain.Tests;

// ADR-035: the aggregate raises its own domain events (UC-224). / El agregado levanta sus propios eventos de dominio (UC-224).
public sealed class BookingDomainEventsTests
{
    private readonly Scenario _s = new();

    [Fact]
    public void A_new_booking_has_raised_nothing()
    {
        new BookingBuilder(_s).Build().DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Confirm_raises_BookingWasConfirmed_with_the_price_total()
    {
        var booking = new BookingBuilder(_s).Confirmed().Build();

        var raised = booking.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<BookingWasConfirmed>();
        raised.BookingId.ShouldBe(booking.Id);
        raised.MemberId.ShouldBe(booking.MemberId);
        raised.Total.ShouldBe(booking.Price.Total);
    }

    [Fact]
    public void Cancel_raises_BookingWasCancelled_with_the_reason_and_the_refund()
    {
        var booking = new BookingBuilder(_s).Confirmed().Build();
        booking.ClearDomainEvents();

        _s.Scheduler.Cancel(_s.Tenant, _s.Member, booking, "changed my mind");

        var raised = booking.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<BookingWasCancelled>();
        raised.Reason.ShouldBe("changed my mind");
        raised.RefundAmount.ShouldBe(booking.Refund?.Amount ?? 0m);
    }

    [Fact]
    public void ClearDomainEvents_empties_the_list()
    {
        var booking = new BookingBuilder(_s).Confirmed().Build();

        booking.ClearDomainEvents();

        booking.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Check_in_raises_no_event_because_nothing_outside_the_module_listens()
    {
        var booking = new BookingBuilder(_s).Confirmed().Build();
        booking.ClearDomainEvents();

        booking.CheckIn(booking.Interval.Start);

        booking.DomainEvents.ShouldBeEmpty();
    }
}
