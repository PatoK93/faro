namespace Faro.SharedKernel;

/// <summary>
/// A resource asked by id does not exist (for this tenant). The API maps it to 404.
/// Un recurso pedido por id no existe (para este tenant). La API lo mapea a 404.
/// </summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException()
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public static NotFoundException For(string resource, Guid id) => new($"{resource} {id} was not found.");
}

/// <summary>
/// The request clashes with data that already exists (for example a duplicated promo code). The API maps it to 409.
/// El pedido choca con datos que ya existen (por ejemplo un código promocional repetido). La API lo mapea a 409.
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException()
    {
    }

    public ConflictException(string message)
        : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Same Idempotency-Key reused with a different payload. The API maps it to 422.
/// Misma Idempotency-Key reutilizada con otro contenido. La API lo mapea a 422.
/// </summary>
public sealed class IdempotencyKeyReuseException : Exception
{
    public IdempotencyKeyReuseException()
    {
    }

    public IdempotencyKeyReuseException(string message)
        : base(message)
    {
    }

    public IdempotencyKeyReuseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// A request value is well formed but not acceptable (for example a close time before the open time). The API maps it to 400.
/// Un valor del pedido está bien formado pero no es aceptable (por ejemplo cierre antes de la apertura). La API lo mapea a 400.
/// </summary>
public sealed class RequestValidationException : Exception
{
    public RequestValidationException()
    {
    }

    public RequestValidationException(string message)
        : base(message)
    {
    }

    public RequestValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
