namespace Faro.Tenants.Domain;

public readonly record struct DailyHours
{
    // Tells System.Text.Json to use this constructor (structs default to the parameterless one); the persistence layer stores hours as JSON.
    // Le indica a System.Text.Json que use este constructor (los structs usan el sin parámetros); la persistencia guarda los horarios como JSON.
    [System.Text.Json.Serialization.JsonConstructor]
    public DailyHours(TimeOnly open, TimeOnly close)
    {
        if (close <= open)
        {
            throw new ArgumentException("Closing time must be after opening time.", nameof(close));
        }

        Open = open;
        Close = close;
    }

    public TimeOnly Open { get; }

    public TimeOnly Close { get; }
}

/// <summary>
/// Opening hours per weekday, expressed in the local time of the location.
/// Horario de atención por día de la semana, en la hora local de la sede.
/// </summary>
public sealed class OpeningHours
{
    private readonly Dictionary<DayOfWeek, DailyHours> _days;

    public OpeningHours(IReadOnlyDictionary<DayOfWeek, DailyHours> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        _days = new Dictionary<DayOfWeek, DailyHours>(days);
    }

    public static OpeningHours Uniform(IEnumerable<DayOfWeek> days, TimeOnly open, TimeOnly close)
    {
        ArgumentNullException.ThrowIfNull(days);
        var hours = new DailyHours(open, close);
        return new OpeningHours(days.ToDictionary(d => d, _ => hours));
    }

    /// <summary>
    /// True when [start, end] fits entirely inside the opening hours of the given day.
    /// Verdadero si [inicio, fin] cabe por completo en el horario de atención del día dado.
    /// </summary>
    /// <summary>Opening hours per day, read-only (used to persist them). / Horarios por día, solo lectura (para persistirlos).</summary>
    public IReadOnlyDictionary<DayOfWeek, DailyHours> Days => _days;

    public bool Contains(DayOfWeek day, TimeOnly start, TimeOnly end) =>
        _days.TryGetValue(day, out var hours) && start >= hours.Open && end <= hours.Close;
}
