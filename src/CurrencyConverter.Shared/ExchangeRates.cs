namespace CurrencyConverter.Shared;

public sealed record ExchangeRates(DateOnly Date, IReadOnlyList<Currency> Currencies);
