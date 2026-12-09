using System.ComponentModel.DataAnnotations;
using Ticketing.Domain.Common;

namespace Ticketing.Application.Common;

/// <summary>An amount in minor units (cents) and its ISO currency, as JSON: <c>{ "amount": 4500, "currency": "EUR" }</c>.</summary>
public sealed record MoneyDto(long Amount, [Required] string Currency)
{
    public static MoneyDto From(Money money) => new(money.Amount, money.Currency);

    public Result<Money> ToMoney() => Money.Create(Amount, Currency);
}
