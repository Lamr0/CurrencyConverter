namespace CurrencyConverter.Shared;

/// <summary>Курсы валют на конкретную дату. Этот же контракт передаётся между сервером и клиентом.</summary>
public sealed record ExchangeRates(DateOnly Date, IReadOnlyList<Currency> Currencies);
