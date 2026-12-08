using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Common;

namespace Ticketing.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Money"/> to an amount column in minor units plus a <c>currency char(3)</c>
/// column, and checks both in the database.
/// </summary>
internal static class MoneyMapping
{
    private const string CurrencyColumn = "currency";

    public static ComplexPropertyBuilder<Money> MapMoney(this ComplexPropertyBuilder<Money> money, string amountColumn)
    {
        money.Property(static m => m.Amount).HasColumnName(amountColumn);
        money.Property(static m => m.Currency).HasColumnName(CurrencyColumn).HasMaxLength(3).IsFixedLength();
        return money;
    }

    /// <summary>The amount is not negative and the currency is three upper-case letters, as <see cref="Money.Create"/> demands.</summary>
    public static TableBuilder<TEntity> HasMoneyChecks<TEntity>(this TableBuilder<TEntity> table, string amountColumn)
        where TEntity : class
    {
        var name = table.Name ?? throw new InvalidOperationException("Name the table before adding money checks.");
        table.HasCheckConstraint($"ck_{name}_{amountColumn}_not_negative", $"{amountColumn} >= 0");
        table.HasCheckConstraint($"ck_{name}_{CurrencyColumn}_iso", $"{CurrencyColumn} ~ '^[A-Z]{{3}}$'");
        return table;
    }
}
