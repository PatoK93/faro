namespace Faro.SharedKernel;

/// <summary>
/// Half-open interval [Start, End) in UTC (BR-01, OD-01).
/// Intervalo semiabierto [Inicio, Fin) en UTC (BR-01, OD-01).
/// </summary>
public readonly record struct TimeInterval
{
    public TimeInterval(DateTimeOffset start, DateTimeOffset end)
    {
        var s = start.ToUniversalTime();
        var e = end.ToUniversalTime();
        if (e <= s)
        {
            throw new ArgumentException("End must be after start.", nameof(end));
        }

        Start = s;
        End = e;
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public TimeSpan Duration => End - Start;

    /// <summary>
    /// [a,b) and [b,c) do not overlap: touching endpoints are free.
    /// [a,b) y [b,c) no se solapan: los extremos que se tocan están libres.
    /// </summary>
    public bool Overlaps(TimeInterval other) => Start < other.End && other.Start < End;

    public TimeInterval ExtendEnd(TimeSpan extra) => new(Start, End + extra);
}
