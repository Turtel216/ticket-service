namespace Ticketing.Domain.Common;

/// <summary>
/// An amount in minor units (cents) of an ISO 4217 currency. Never a floating-point number,
/// so totals add up exactly.
/// </summary>
public sealed record Money
{

    private Money(long amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public long Amount { get; }

    /// <summary>Three upper-case letters, such as <c>EUR</c>.</summary>
    public string Currency { get; }

    public static Result<Money> Create(long amount, string currency) =>
        (amount, NormalizeCurrency(currency)) switch
        {
            ( < 0, _) => DomainError.Validation($"Amount {amount} must not be negative."),
            (_, null) => DomainError.Validation($"'{currency}' is not a three-letter ISO currency code."),
            (_, { } code) => new Money(amount, code),
        };

    public static Money operator +(Money left, Money right) =>
        left.Currency == right.Currency
            ? new Money(checked(left.Amount + right.Amount), left.Currency)
            : throw new InvalidOperationException($"Cannot add {right.Currency} to {left.Currency}.");

    public Money Add(Money other) => this + other;

    public override string ToString() => $"{Amount} {Currency}";

    private static string? NormalizeCurrency(string? currency) =>
        currency is { Length: 3 } && currency.All(char.IsAsciiLetter) ? currency.ToUpperInvariant() : null;
}
