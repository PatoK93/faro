namespace Faro.SharedKernel;

/// <summary>One page of a listing plus the total count. / Una página de un listado más el total.</summary>
public sealed record PagedItems<T>(IReadOnlyList<T> Items, int Total);
