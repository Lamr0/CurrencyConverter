using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Abstractions;

/// <summary>Источник курсов (наш веб-сервер). Возвращает null, если на эту дату курсов нет.</summary>
public interface IRatesApi
{
    Task<ExchangeRates?> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default);
}
