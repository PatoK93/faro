namespace Faro.SharedKernel;

/// <summary>One page of a listing plus the total count. / Una página de un listado más el total.</summary>
public sealed record PagedItems<T>(IReadOnlyList<T> Items, int Total);

/// <summary>
/// One slice of a keyset (cursor) listing: the items and the opaque cursor of the next slice, null at the end. No total: counting is what a cursor avoids (gaps step 5).
/// Una porción de un listado por cursor (keyset): los ítems y el cursor opaco de la siguiente, null al final. Sin total: contar es lo que el cursor evita (gaps, paso 5).
/// </summary>
public sealed record CursorItems<T>(IReadOnlyList<T> Items, string? NextCursor);
