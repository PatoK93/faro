using System.Text.RegularExpressions;
using Faro.E2E.Pages;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Faro.E2E;

/// <summary>UC-159 / NFR-84: the booking flow (UC-20 to UC-23) in .NET, through page objects. / El flujo de reservas en .NET, con páginas modelo.</summary>
public sealed class BookingFlowTests(E2EEnvironment env) : FaroTest(env)
{
    [Fact]
    public async Task Spaces_are_listed_and_filtered_by_type_and_capacity()
    {
        await new LoginPage(Page).SignInAsync("ana");
        var spaces = new SpacesPage(Page);

        await Expect(spaces.Cards).ToHaveCountAsync(4);
        await spaces.FilterByTypeAsync("MeetingRoom");
        await Expect(spaces.Cards).ToHaveCountAsync(2);
        await spaces.FilterByMinCapacityAsync("8");
        await Expect(spaces.Cards).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task Book_confirm_and_cancel_a_room()
    {
        // Slot 19:00 of Room A: the TypeScript suite uses 10:00 and 17:00 (Room A), 14:00 (Room B) and the assistant 11:00; sharing a slot made the first version fail. / La franja 19:00 de Room A: la suite de TypeScript usa 10, 17, 14 y 11; compartir franja hizo fallar la primera versión.
        await new LoginPage(Page).SignInAsync("ana");
        await new AvailabilityPage(Page).PickSlotAsync("Room A", "19");
        var booking = new BookingPage(Page);

        await booking.ReserveAsync();
        await Expect(booking.Price.GetByRole(AriaRole.Heading, new() { Name = "Reserva pendiente" })).ToBeVisibleAsync();
        await Expect(booking.Price.GetByTestId("total")).ToContainTextAsync("$");

        await booking.ConfirmAsync();
        await Expect(booking.Price.GetByRole(AriaRole.Heading, new() { Name = "Reserva confirmada" })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(booking.Price.GetByTestId("invoice")).ToContainTextAsync("Factura A-");

        await Page.GotoAsync("/mis-reservas");
        var mine = new MyBookingsPage(Page);
        await Expect(mine.RowFor("Room A", "19:00").GetByText("Confirmada")).ToBeVisibleAsync();

        await mine.CancelAsync("Room A", "19:00", "Cambio de planes");
        await Expect(Page.GetByTestId("notice")).ToContainTextAsync("Reserva cancelada");
        // earlier runs leave their own cancelled rows: look at the first one / corridas anteriores dejan filas canceladas propias: mirar la primera
        await Expect(mine.FirstRowFor("Room A", "19:00").GetByText("Cancelada")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Availability_validates_the_minimum_duration()
    {
        await new LoginPage(Page).SignInAsync("ana", "/disponibilidad");

        await Page.GetByLabel("Duración (minutos)").FillAsync("10");

        await Expect(Page.GetByText(new Regex("La duración mínima es de 30 minutos"))).ToBeVisibleAsync();
    }
}
