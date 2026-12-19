using Faro.Billing.Domain;
using Shouldly;

namespace Faro.Domain.Tests;

// BR-52: a credit note offsets a paid invoice; the invoice is never edited (BR-51). / BR-52: la nota de crédito compensa una factura pagada; la factura nunca se edita (BR-51).
public sealed class CreditNoteTests
{
    private readonly Scenario _s = new();

    private Invoice Paid()
    {
        var invoice = Invoice.Draft(_s.Tenant.Id, Guid.NewGuid(), Guid.NewGuid(), 100m, 21m, 121m, Currency.Ars, Scenario.Now);
        invoice.MarkPaid("A-0000001", Scenario.Now);
        return invoice;
    }

    [Fact]
    public void A_full_credit_note_mirrors_the_invoice_and_links_to_it()
    {
        var invoice = Paid();

        var note = CreditNote.Issue(invoice, 121m, "NC-0000001", "cancelled", Scenario.Now);

        note.InvoiceId.ShouldBe(invoice.Id);
        note.BookingId.ShouldBe(invoice.BookingId!.Value);
        (note.Net, note.Vat, note.Total).ShouldBe((100m, 21m, 121m));
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.Total.ShouldBe(121m);
    }

    [Fact]
    public void A_partial_credit_note_keeps_the_proportion_and_net_plus_tax_is_the_total()
    {
        var note = CreditNote.Issue(Paid(), 60.50m, "NC-0000001", "late cancellation", Scenario.Now);

        note.Net.ShouldBe(50m);
        note.Vat.ShouldBe(10.50m);
        (note.Net + note.Vat).ShouldBe(note.Total);
    }

    [Fact]
    public void Rounding_cents_go_to_the_tax_so_the_parts_always_add_up()
    {
        var note = CreditNote.Issue(Paid(), 33.33m, "NC-0000001", "partial", Scenario.Now);

        (note.Net + note.Vat).ShouldBe(33.33m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(121.01)]
    public void The_amount_must_be_positive_and_at_most_the_invoice_total(double amount)
    {
        var ex = Should.Throw<DomainException>(() => CreditNote.Issue(Paid(), (decimal)amount, "NC-0000001", "x", Scenario.Now));

        ex.Code.ShouldBe(DomainErrorCode.InvalidCreditNote);
        ex.Rule.ShouldBe("BR-52");
    }

    [Fact]
    public void A_draft_invoice_has_nothing_to_offset()
    {
        var draft = Invoice.Draft(_s.Tenant.Id, Guid.NewGuid(), Guid.NewGuid(), 100m, 21m, 121m, Currency.Ars, Scenario.Now);

        var ex = Should.Throw<DomainException>(() => CreditNote.Issue(draft, 10m, "NC-0000001", "x", Scenario.Now));

        ex.Rule.ShouldBe("BR-52");
    }
}
