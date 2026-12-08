using Shouldly;

namespace Faro.Domain.Tests;

// UC-10 (edit and logical delete) and UC-11 (free slots).
// UC-10 (edición y baja lógica) y UC-11 (franjas libres).
public sealed class CatalogAndAvailabilityTests
{
    private readonly Scenario _s = new();

    private static readonly DateOnly Tuesday = new(2026, 12, 8);

    [Fact]
    public void Space_update_changes_catalog_data_but_not_type_or_location()
    {
        _s.Room.Update("Room B", 8, 6000m, SpaceAttributes.Screen | SpaceAttributes.Whiteboard);

        _s.Room.Name.ShouldBe("Room B");
        _s.Room.Capacity.ShouldBe(8);
        _s.Room.HourlyRate.ShouldBe(6000m);
        _s.Room.Type.ShouldBe(SpaceType.MeetingRoom);
        _s.Room.LocationId.ShouldBe(_s.Location.Id);
    }

    [Fact]
    public void Inactive_space_takes_no_new_bookings()
    {
        _s.Room.Deactivate();

        var ex = Should.Throw<DomainException>(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)));
        ex.Code.ShouldBe(DomainErrorCode.SpaceInactive);

        _s.Room.Activate();
        _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)).Status.ShouldBe(BookingStatus.Pending);
    }

    [Fact]
    public void Inactive_location_takes_no_new_bookings_in_any_of_its_spaces()
    {
        _s.Location.Deactivate();

        var ex = Should.Throw<DomainException>(() => _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0)));
        ex.Code.ShouldBe(DomainErrorCode.LocationInactive);
    }

    [Fact]
    public void Deactivating_a_space_keeps_its_existing_bookings()
    {
        var booking = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));

        _s.Booth.Deactivate();

        booking.Status.ShouldBe(BookingStatus.Pending);
    }

    [Fact]
    public void Free_slots_on_an_empty_day_cover_the_whole_opening_hours_on_a_30_minute_grid()
    {
        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, Tuesday, TimeSpan.FromHours(1), []);

        // 08:00 to 20:00 with 1 h bookings: starts 08:00 ... 19:00 = 23 slots.
        slots.Count.ShouldBe(23);
        slots[0].Start.ShouldBe(Scenario.Tuesday(8, 0, 9, 0).Start);
        slots[^1].End.ShouldBe(Scenario.Tuesday(19, 0, 20, 0).End);
        slots.ShouldBe(slots.OrderBy(x => x.Start));
    }

    [Fact]
    public void Free_slots_skip_booked_times()
    {
        var existing = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));

        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, Tuesday, TimeSpan.FromHours(1), [existing]);

        slots.ShouldNotContain(x => x.Overlaps(existing.Interval));
        slots.ShouldContain(x => x.Start == Scenario.Tuesday(9, 0, 10, 0).Start);
        slots.ShouldContain(x => x.Start == Scenario.Tuesday(11, 0, 12, 0).Start);
    }

    [Fact]
    public void Free_slots_for_meeting_rooms_keep_the_cleaning_buffer()
    {
        var existing = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0));

        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Room.Id, Tuesday, TimeSpan.FromHours(1), [existing]);

        // 11:00 is inside the 10-minute buffer after the booking; 11:30 is free.
        slots.ShouldNotContain(x => x.Start == Scenario.Tuesday(11, 0, 12, 0).Start);
        slots.ShouldContain(x => x.Start == Scenario.Tuesday(11, 30, 12, 30).Start);
    }

    [Fact]
    public void Free_slots_skip_times_without_the_minimum_notice()
    {
        // Frozen clock is Monday 09:00 local: asking for Monday leaves out everything before 09:15 (BR-05).
        var monday = new DateOnly(2026, 12, 7);

        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, monday, TimeSpan.FromHours(1), []);

        slots[0].Start.ShouldBe(Scenario.Local(7, 9, 30, 10, 30).Start);
    }

    [Fact]
    public void Free_slots_are_empty_on_a_closed_day()
    {
        var sunday = new DateOnly(2026, 12, 13);

        _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, sunday, TimeSpan.FromHours(1), []).ShouldBeEmpty();
    }

    [Fact]
    public void Free_slots_with_an_invalid_duration_throw_a_typed_error()
    {
        var ex = Should.Throw<DomainException>(() =>
            _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, Tuesday, TimeSpan.FromMinutes(45), []));
        ex.Code.ShouldBe(DomainErrorCode.InvalidDuration);

        var desk = Should.Throw<DomainException>(() =>
            _s.Scheduler.FreeSlots(_s.Tenant, _s.Desk.Id, Tuesday, TimeSpan.FromHours(2), []));
        desk.Code.ShouldBe(DomainErrorCode.DurationExceedsMaximum);
    }
}
