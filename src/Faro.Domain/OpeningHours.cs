namespace Faro.Domain;

public readonly record struct DailyHours
{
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
    public bool Contains(DayOfWeek day, TimeOnly start, TimeOnly end) =>
        _days.TryGetValue(day, out var hours) && start >= hours.Open && end <= hours.Close;
}
