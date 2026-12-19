using CurrencyConverter.Shared;

namespace CurrencyConverter.Tests.Helpers;

internal static class TestData
{
    public static ExchangeRates Rates(DateOnly date) => new(date,
    [
        Currency.Rub,
        new Currency("USD", "Доллар США", 1, 80m),
        new Currency("EUR", "Евро", 1, 100m),
        new Currency("JPY", "Японских иен", 100, 50m)
    ]);
}
