using CurrencyConverter.Shared;

namespace CurrencyConverter.Tests.Helpers;

internal static class TestData
{
    /// <summary>USD = 80 руб., EUR = 100 руб., 100 JPY = 50 руб.</summary>
    public static ExchangeRates Rates(DateOnly date) => new(date,
    [
        Currency.Rub,
        new Currency("USD", "Доллар США", 1, 80m),
        new Currency("EUR", "Евро", 1, 100m),
        new Currency("JPY", "Японских иен", 100, 50m)
    ]);
}
