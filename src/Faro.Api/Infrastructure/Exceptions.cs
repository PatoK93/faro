namespace Faro.Api.Infrastructure;

/// <summary>
/// A resource asked by id does not exist (for this tenant). Maps to 404.
/// Un recurso pedido por id no existe (para este tenant). Se mapea a 404.
/// </summary>
internal sealed class NotFoundException : Exception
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
/// The request clashes with data that already exists (for example a duplicated promo code). Maps to 409.
/// El pedido choca con datos que ya existen (por ejemplo un código promocional repetido). Se mapea a 409.
/// </summary>
internal sealed class ConflictException : Exception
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
/// Same Idempotency-Key reused with a different payload. Maps to 422.
/// Misma Idempotency-Key reutilizada con otro contenido. Se mapea a 422.
/// </summary>
internal sealed class IdempotencyKeyReuseException : Exception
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
