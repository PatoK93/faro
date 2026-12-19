namespace Faro.Domain.Tests;

/// <summary>
/// Test Data Builder (step 7, gaps): a booking with sensible defaults (Room A, Tuesday 10:00 to 11:00, the scenario member); a test names only what matters to it.
/// Builder de datos de prueba (paso 7, gaps): una reserva con valores razonables (Sala A, martes 10:00 a 11:00, el miembro del escenario); cada test nombra solo lo que le importa.
/// </summary>
internal sealed class BookingBuilder(Scenario scenario)
{
    private Space _space = scenario.Room;
    private TimeInterval _interval = Scenario.Tuesday(10, 0, 11, 0);
    private Member? _member;
    private int _attendees = 1;
    private bool _confirmed;

    public BookingBuilder In(Space space)
    {
        _space = space;
        return this;
    }

    public BookingBuilder During(TimeInterval interval)
    {
        _interval = interval;
        return this;
    }

    public BookingBuilder For(Member member)
    {
        _member = member;
        return this;
    }

    public BookingBuilder WithAttendees(int attendees)
    {
        _attendees = attendees;
        return this;
    }

    public BookingBuilder Confirmed()
    {
        _confirmed = true;
        return this;
    }

    public Booking Build()
    {
        var booking = scenario.Book(_space, _interval, _member, _attendees);
        if (_confirmed)
        {
            scenario.Scheduler.Confirm(scenario.Tenant, _member ?? scenario.Member, booking, [booking]);
        }

        return booking;
    }
}
