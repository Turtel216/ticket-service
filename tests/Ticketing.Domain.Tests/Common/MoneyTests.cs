using Ticketing.Domain.Common;

namespace Ticketing.Domain.Tests.Common;

public sealed class MoneyTests
{
    [Theory]
    [InlineData(0, "EUR")]
    [InlineData(4500, "USD")]
    [InlineData(long.MaxValue, "GBP")]

    public void Valid_amount_and_currency_create_money(long amount, string currency)
    {
        var money = Money.Create(amount, currency).ShouldBeSuccess();

        (money.Amount, money.Currency).ShouldBe((amount, currency));
    }

    [Fact]
    public void Currency_is_upper_cased() =>
        Money.Create(100, "eur").ShouldBeSuccess().Currency.ShouldBe("EUR");

    [Fact]
    public void Negative_amount_is_rejected() =>
        Money.Create(-1, "EUR").ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Theory]
    [InlineData("")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    [InlineData("ÄÖÜ")]
    public void Currency_that_is_not_three_ascii_letters_is_rejected(string currency) =>
        Money.Create(100, currency).ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Money_with_the_same_amount_and_currency_is_equal() =>
        Eur(100).ShouldBe(Eur(100));

    [Fact]
    public void Adding_the_same_currency_sums_the_amounts() =>
        (Eur(4500) + Eur(1250)).ShouldBe(Eur(5750));

    [Fact]
    public void Add_is_the_named_form_of_plus() =>
        Eur(1).Add(Eur(2)).ShouldBe(Eur(3));

    [Fact]
    public void Adding_different_currencies_throws() =>
        Should.Throw<InvalidOperationException>(() => Eur(100) + Money.Create(100, "USD").ShouldBeSuccess());

    [Fact]
    public void Adding_past_the_largest_amount_throws() =>
        Should.Throw<OverflowException>(() => Eur(long.MaxValue) + Eur(1));

    [Fact]
    public void ToString_shows_amount_and_currency() =>
        Eur(4500).ToString().ShouldBe("4500 EUR");

    private static Money Eur(long amount) => Money.Create(amount, "EUR").ShouldBeSuccess();
}
