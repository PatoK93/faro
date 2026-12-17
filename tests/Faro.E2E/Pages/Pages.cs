using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Faro.E2E.Pages;

// Page objects (UC-159): one class per screen, so a change in the screen is fixed in one place and the tests read like the flow.
// Páginas modelo: una clase por pantalla; un cambio en la pantalla se arregla en un solo lugar y las pruebas se leen como el flujo.

/// <summary>Real Keycloak login (authorization code + PKCE). / Login real de Keycloak.</summary>
internal sealed class LoginPage(IPage page)
{
    public async Task SignInAsync(string user, string startUrl = "/espacios")
    {
        await page.GotoAsync(startUrl);
        await page.Locator("#username").FillAsync(user);
        await page.Locator("#password").FillAsync(E2EEnvironment.DemoPassword);
        await page.Locator("#kc-login").ClickAsync();
        await page.WaitForURLAsync(u => u.StartsWith(E2EEnvironment.Front.GetLeftPart(UriPartial.Authority), StringComparison.Ordinal));
        await page.GetByTestId("whoami").WaitForAsync();
    }
}

internal sealed class SpacesPage(IPage page)
{
    public ILocator Cards => page.GetByTestId("space-card");

    public Task OpenAsync() => page.GotoAsync("/espacios");

    public async Task FilterByTypeAsync(string type) => await page.GetByLabel("Tipo").SelectOptionAsync(type);

    public async Task FilterByMinCapacityAsync(string capacity) => await page.GetByLabel("Capacidad mínima").FillAsync(capacity);
}

internal sealed class AvailabilityPage(IPage page)
{
    public async Task PickSlotAsync(string room, string hour)
    {
        await page.GotoAsync("/disponibilidad");
        var card = page.GetByRole(AriaRole.Region, new() { Name = $"Franjas de {room}" });
        await Expect(card).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Link, new() { NameRegex = new Regex($"^{hour}:00 a .*reservar {room}$") }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex(@"/reservar\?"));
    }
}

internal sealed class BookingPage(IPage page)
{
    public ILocator Price => page.GetByRole(AriaRole.Region, new() { Name = "Precio de la reserva" });

    public Task ReserveAsync() => page.GetByRole(AriaRole.Button, new() { Name = "Reservar", Exact = true }).ClickAsync();

    public Task ConfirmAsync() => Price.GetByRole(AriaRole.Button, new() { Name = "Confirmar reserva" }).ClickAsync();
}

internal sealed class MyBookingsPage(IPage page)
{
    public ILocator RowFor(string space, string hour) => page.GetByTestId("booking-row").Filter(new() { HasText = space }).Filter(new() { HasText = hour });

    public ILocator FirstRowFor(string space, string hour) => RowFor(space, hour).First;

    public async Task CancelAsync(string space, string hour, string reason)
    {
        await RowFor(space, hour).GetByRole(AriaRole.Button, new() { Name = $"Cancelar {space}" }).ClickAsync();
        var panel = page.GetByTestId("cancel-panel");
        await panel.GetByRole(AriaRole.Textbox, new() { Name = "Motivo" }).FillAsync(reason);
        await panel.GetByRole(AriaRole.Button, new() { Name = "Confirmar cancelación" }).ClickAsync();
    }
}
