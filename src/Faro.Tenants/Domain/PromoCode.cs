namespace Faro.Tenants.Domain;

/// <summary>
/// Promotional code with validity window and usage cap (BR-24). One code per booking; it never stacks with the plan discount.
/// Código promocional con vigencia y tope de usos (BR-24). Un código por reserva; nunca se suma al descuento de plan.
/// </summary>
public sealed class PromoCode
{
    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private PromoCode() => Code = null!;

    public PromoCode(string code, decimal discountRate, DateTimeOffset validFrom, DateTimeOffset validUntil, int maxUses)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(discountRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(discountRate, 1m);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxUses, 1);
        if (validUntil <= validFrom)
        {
            throw new ArgumentException("The validity window must end after it starts.", nameof(validUntil));
        }

        Code = code.Trim().ToUpperInvariant();
        DiscountRate = discountRate;
        ValidFrom = validFrom.ToUniversalTime();
        ValidUntil = validUntil.ToUniversalTime();
        MaxUses = maxUses;
    }

    /// <summary>Stored in upper case; lookups ignore case. / Se guarda en mayúsculas; las búsquedas ignoran mayúsculas.</summary>
    public string Code { get; }

    public decimal DiscountRate { get; }

    public DateTimeOffset ValidFrom { get; }

    public DateTimeOffset ValidUntil { get; }

    public int MaxUses { get; }

    public int Uses { get; private set; }

    public bool IsValidAt(DateTimeOffset now) => now >= ValidFrom && now < ValidUntil;

    public bool HasUsesLeft => Uses < MaxUses;

    /// <summary>
    /// Counts one use; called when a booking that carries the code is confirmed.
    /// Cuenta un uso; se llama al confirmar una reserva que lleva el código.
    /// </summary>
    public void Redeem()
    {
        if (!HasUsesLeft)
        {
            throw new DomainException(DomainErrorCode.PromoCodeExhausted, "BR-24", $"The promo code {Code} reached its usage cap.");
        }

        Uses++;
    }
}
