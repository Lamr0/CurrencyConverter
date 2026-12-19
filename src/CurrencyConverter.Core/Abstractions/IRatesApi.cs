using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Abstractions;

public interface IRatesApi
{
    Task<ExchangeRates?> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default);
}
