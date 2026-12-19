using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Abstractions;

public interface IRatesService
{
    Task<ExchangeRates> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default);
}
