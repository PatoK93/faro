using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace Faro.Api.Tests;

// UC-10 catalog, UC-11 availability, UC-14 my bookings, correlation id and NFR-01.
// UC-10 catálogo, UC-11 disponibilidad, UC-14 mis reservas, id de correlación y NFR-01.
public sealed class CatalogAvailabilityTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public CatalogAvailabilityTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Space_can_be_edited_and_logically_deleted()
    {
        var s = await _factory.SeedAsync(_http);

        var put = await _http.PutAsJsonAsync($"{s.Url}/spaces/{s.Room}", new { name = "Room B", capacity = 8, hourlyRate = 6000 }, ApiFactory.Json);
        put.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await put.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString().ShouldBe("Room B");

        (await _http.DeleteAsync($"{s.Url}/spaces/{s.Room}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var listed = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces");
        listed.GetProperty("total").GetInt32().ShouldBe(1);
        var withInactive = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces?includeInactive=true");
        withInactive.GetProperty("total").GetInt32().ShouldBe(2);

        var booking = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        booking.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await booking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("SpaceInactive");
    }

    [Fact]
    public async Task Location_can_be_listed_edited_and_logically_deleted()
    {
        var s = await _factory.SeedAsync(_http);
        var list = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/locations");
        var locationId = list.GetProperty("items")[0].GetProperty("id").GetString();

        var put = await _http.PutAsJsonAsync(
            $"{s.Url}/locations/{locationId}",
            new { name = "Palermo Soho", address = "Otra 456", openDays = new[] { "Monday" }, open = "09:00:00", close = "18:00:00" },
            ApiFactory.Json);
        put.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await _http.DeleteAsync($"{s.Url}/locations/{locationId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/locations")).GetProperty("total").GetInt32().ShouldBe(0);

        var booking = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 10), ApiFactory.Json);
        booking.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await booking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("LocationInactive");
    }

    [Fact]
    public async Task Spaces_filter_by_type_and_minimum_capacity()
    {
        var s = await _factory.SeedAsync(_http);

        var rooms = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces?type=MeetingRoom");
        rooms.GetProperty("total").GetInt32().ShouldBe(1);
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces?minCapacity=5")).GetProperty("total").GetInt32().ShouldBe(1);
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces?minCapacity=7")).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Availability_lists_free_slots_in_local_time_and_skips_booked_ones()
    {
        var s = await _factory.SeedAsync(_http);
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 10), ApiFactory.Json)).EnsureSuccessStatusCode();

        var a = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/availability?spaceId={s.Booth}&date=2026-12-08&durationMinutes=60");

        var space = a.GetProperty("spaces")[0];
        space.GetProperty("timeZone").GetString().ShouldBe("America/Argentina/Buenos_Aires");
        var starts = space.GetProperty("slots").EnumerateArray().Select(x => x.GetProperty("start").GetString()!).ToList();
        starts.ShouldContain("2026-12-08T09:00:00-03:00");
        starts.ShouldNotContain("2026-12-08T10:00:00-03:00");
        starts.ShouldNotContain("2026-12-08T09:30:00-03:00");
        starts.ShouldContain("2026-12-08T11:00:00-03:00");
        starts.ShouldBe([.. starts.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task Availability_by_type_covers_every_active_space_of_that_type()
    {
        var s = await _factory.SeedAsync(_http);

        var a = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/availability?type=MeetingRoom&date=2026-12-08&durationMinutes=60");

        a.GetProperty("spaces").GetArrayLength().ShouldBe(1);
        a.GetProperty("spaces")[0].GetProperty("spaceName").GetString().ShouldBe("Room A");
    }

    [Fact]
    public async Task Availability_needs_exactly_one_of_space_or_type_and_a_valid_duration()
    {
        var s = await _factory.SeedAsync(_http);

        (await _http.GetAsync($"{s.Url}/availability?date=2026-12-08")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _http.GetAsync($"{s.Url}/availability?spaceId={s.Booth}&type=PhoneBooth&date=2026-12-08")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _http.GetAsync($"{s.Url}/availability?spaceId={s.Booth}&date=2026-12-08&durationMinutes=10")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var odd = await _http.GetAsync($"{s.Url}/availability?spaceId={s.Booth}&date=2026-12-08&durationMinutes=45");
        odd.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Bookings_filter_by_member_and_date_range()
    {
        var s = await _factory.SeedAsync(_http);
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 9), ApiFactory.Json)).EnsureSuccessStatusCode();
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 15), ApiFactory.Json)).EnsureSuccessStatusCode();
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 12), ApiFactory.Json)).EnsureSuccessStatusCode();

        var mine = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings?memberId={s.Member}");
        mine.GetProperty("total").GetInt32().ShouldBe(2);

        var morning = await _http.GetFromJsonAsync<JsonElement>(
            $"{s.Url}/bookings?memberId={s.Member}&from={Uri.EscapeDataString("2026-12-08T08:00:00-03:00")}&to={Uri.EscapeDataString("2026-12-08T12:00:00-03:00")}");
        morning.GetProperty("total").GetInt32().ShouldBe(1);

        var bad = await _http.GetAsync($"{s.Url}/bookings?from={Uri.EscapeDataString("2026-12-08T12:00:00-03:00")}&to={Uri.EscapeDataString("2026-12-08T08:00:00-03:00")}");
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Correlation_id_is_echoed_generated_and_put_in_problem_details()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/tenants/{Guid.NewGuid()}");
        request.Headers.Add("X-Correlation-Id", "abc-123");
        var response = await _http.SendAsync(request);

        response.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("abc-123");
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("correlationId").GetString().ShouldBe("abc-123");

        using var unsafeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/tenants/{Guid.NewGuid()}");
        unsafeRequest.Headers.Add("X-Correlation-Id", "bad value\twith spaces");
        var generated = await _http.SendAsync(unsafeRequest);
        generated.Headers.GetValues("X-Correlation-Id").Single().ShouldNotContain(" ");
        generated.Headers.GetValues("X-Correlation-Id").Single().Length.ShouldBe(32);
    }

    [Fact]
    public async Task Availability_p95_stays_under_300_ms_with_40_spaces_and_a_busy_day()
    {
        // NFR-01: test data in SQL Server, 40 spaces and 120 bookings on the day.
        var s = await _factory.SeedAsync(_http);
        var locationId = (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/locations")).GetProperty("items")[0].GetProperty("id").GetGuid();
        var members = new List<Guid>();
        for (var i = 0; i < 40; i++)
        {
            members.Add((await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/members", new { name = $"M{i}", email = $"m{i}@example.test" })).Id);
        }

        for (var i = 0; i < 40; i++)
        {
            var space = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/spaces", new { locationId, name = $"Desk {i}", type = "PhoneBooth", capacity = 1, hourlyRate = 800 });
            for (var hour = 9; hour < 18; hour += 3)
            {
                (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, space.Id, members[i], hour), ApiFactory.Json)).EnsureSuccessStatusCode();
            }
        }

        var times = new List<double>();
        for (var i = 0; i < 100; i++)
        {
            var watch = Stopwatch.StartNew();
            var response = await _http.GetAsync($"{s.Url}/availability?type=PhoneBooth&date=2026-12-08&durationMinutes=60");
            watch.Stop();
            response.EnsureSuccessStatusCode();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        times[94].ShouldBeLessThan(300);
    }
}
