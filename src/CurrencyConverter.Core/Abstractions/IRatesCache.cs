using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Abstractions;

/// <summary>Локальное хранилище уже загруженных курсов (SQLite).</summary>
public interface IRatesCache
{
    Task<ExchangeRates?> GetAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task SaveAsync(ExchangeRates rates, CancellationToken cancellationToken = default);
}
