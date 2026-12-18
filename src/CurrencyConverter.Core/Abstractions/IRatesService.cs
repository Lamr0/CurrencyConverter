using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Abstractions;

public interface IRatesService
{
    /// <summary>
    /// Возвращает курсы на дату. Если на неё курсов нет, идёт по дням назад и возвращает ближайшие;
    /// фактическая дата лежит в <see cref="ExchangeRates.Date"/>.
    /// </summary>
    Task<ExchangeRates> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default);
}
