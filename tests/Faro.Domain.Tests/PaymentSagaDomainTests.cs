using Faro.Billing.Domain;
using Shouldly;

namespace Faro.Domain.Tests;

/// <summary>
/// UC-61 / UC-62: the domain side of the payment saga. The booking remembers where the payment is; the invoice only moves forward (BR-51, BR-55).
/// UC-61 / UC-62: el lado de dominio de la saga de pago. La reserva recuerda dónde está el pago; la factura solo avanza (BR-51, BR-55).
/// </summary>
public sealed class PaymentSagaDomainTests
{
    private readonly Scenario _s = new();

    private Booking Pending() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0));

    private Invoice Draft() => Invoice.Draft(_s.Tenant.Id, Guid.NewGuid(), Guid.NewGuid(), 100m, 21m, 121m, Currency.Ars, Scenario.Now);

    [Fact]
    public void Asking_for_payment_marks_the_booking_and_creates_the_key_once()
    {
        var booking = Pending();

        booking.RequestPayment(_s.Clock.GetUtcNow()).ShouldBeTrue();
        var key = booking.PaymentKey;

        booking.PaymentStatus.ShouldBe(PaymentStatus.AwaitingPayment);
        key.ShouldNotBeNull();
        booking.RequestPayment(_s.Clock.GetUtcNow()).ShouldBeFalse(); // confirming twice does not ask twice (BR-54) / confirmar dos veces no pide dos veces
        booking.PaymentKey.ShouldBe(key);
    }

    [Fact]
    public void Asking_for_payment_after_the_booking_expired_fails_like_confirming_does()
    {
        var booking = Pending();
        _s.Clock.Advance(TimeSpan.FromMinutes(15));

        Should.Throw<DomainException>(() => booking.RequestPayment(_s.Clock.GetUtcNow())).Code.ShouldBe(DomainErrorCode.BookingExpired);
        booking.PaymentStatus.ShouldBe(PaymentStatus.None);
    }

    [Fact]
    public void Asking_for_payment_on_a_booking_that_is_not_pending_fails()
    {
        var booking = Pending();
        booking.Cancel(_s.Clock.GetUtcNow(), "Changed plans");

        Should.Throw<DomainException>(() => booking.RequestPayment(_s.Clock.GetUtcNow())).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        booking.PaymentStatus.ShouldBe(PaymentStatus.None);
    }

    [Fact]
    public void A_paid_booking_keeps_the_invoice_number()
    {
        var booking = Pending();
        booking.RequestPayment(_s.Clock.GetUtcNow());

        booking.RecordPaid("A-0001");

        booking.PaymentStatus.ShouldBe(PaymentStatus.Paid);
        booking.InvoiceNumber.ShouldBe("A-0001");
    }

    [Theory]
    [InlineData(PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.TimedOut)]
    public void A_failed_payment_cancels_a_pending_booking(PaymentStatus failure)
    {
        var booking = Pending();
        booking.RequestPayment(_s.Clock.GetUtcNow());

        booking.RecordPaymentFailed(failure, "Payment failed", _s.Clock.GetUtcNow());

        booking.PaymentStatus.ShouldBe(failure);
        booking.Status.ShouldBe(BookingStatus.Cancelled);
    }

    [Fact]
    public void A_failed_payment_does_not_touch_a_booking_that_was_already_cancelled()
    {
        var booking = Pending();
        booking.RequestPayment(_s.Clock.GetUtcNow());
        booking.Cancel(_s.Clock.GetUtcNow(), "Changed plans");

        booking.RecordPaymentFailed(PaymentStatus.Rejected, "Payment failed", _s.Clock.GetUtcNow());

        booking.CancellationReason.ShouldBe("Changed plans");
    }

    [Fact]
    public void Compensation_moves_the_payment_to_refunding_and_then_refunded()
    {
        var booking = Pending();
        booking.RequestPayment(_s.Clock.GetUtcNow());
        booking.RecordPaid("A-0001");

        booking.BeginRefund();
        booking.PaymentStatus.ShouldBe(PaymentStatus.Refunding);
        booking.RecordRefunded();

        booking.PaymentStatus.ShouldBe(PaymentStatus.Refunded);
    }

    [Fact]
    public void An_invoice_gets_its_number_only_when_paid()
    {
        var invoice = Draft();
        invoice.Number.ShouldBeNull();

        invoice.MarkPaid("A-0001", Scenario.Now);

        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.Number.ShouldBe("A-0001");
        invoice.IssuedAt.ShouldBe(Scenario.Now);
    }

    [Fact]
    public void A_voided_invoice_never_gets_a_number()
    {
        var invoice = Draft();

        invoice.Void("Declined", Scenario.Now);

        invoice.Status.ShouldBe(InvoiceStatus.Voided);
        invoice.Number.ShouldBeNull();
        invoice.VoidReason.ShouldBe("Declined");
    }

    [Fact]
    public void A_paid_invoice_cannot_be_voided_or_paid_again_but_can_be_refunded()
    {
        var invoice = Draft();
        invoice.MarkPaid("A-0001", Scenario.Now);

        Should.Throw<DomainException>(() => invoice.Void("x", Scenario.Now)).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        Should.Throw<DomainException>(() => invoice.MarkPaid("A-0002", Scenario.Now)).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        invoice.MarkRefunded("Late approval");

        invoice.Status.ShouldBe(InvoiceStatus.Refunded);
        invoice.Number.ShouldBe("A-0001"); // once issued it is never changed (BR-51) / una vez emitida no se modifica
    }

    [Fact]
    public void Only_a_paid_invoice_can_be_refunded()
    {
        Should.Throw<DomainException>(() => Draft().MarkRefunded("x")).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
    }
}
