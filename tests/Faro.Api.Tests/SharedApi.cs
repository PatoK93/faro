namespace Faro.Api.Tests;

/// <summary>
/// Class fixture: one API and one client shared by every test of a class; the class resets the data with <see cref="ApiFactory.ResetAsync"/>.
/// Fixture de clase: una API y un cliente compartidos por los tests de una clase; la clase reinicia los datos con <see cref="ApiFactory.ResetAsync"/>.
/// </summary>
public sealed class SharedApi : IDisposable
{
    internal ApiFactory Factory { get; } = new();

    internal HttpClient Http { get; }

    public SharedApi() => Http = Factory.CreateClient();

    public void Dispose()
    {
        Http.Dispose();
        Factory.Dispose();
    }
}
