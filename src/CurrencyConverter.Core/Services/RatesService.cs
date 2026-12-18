using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Shared;

namespace CurrencyConverter.Core.Services;

public sealed class RatesService(IRatesApi api, IRatesCache cache, TimeProvider timeProvider) : IRatesService
{
    /// <summary>Сколько дней назад от выбранной даты ищем ближайший курс.</summary>
    public const int MaxLookbackDays = 30;

    public async Task<ExchangeRates> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

        for (var offset = 0; offset <= MaxLookbackDays; offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var dayNumber = date.DayNumber - offset;
            if (dayNumber < DateOnly.MinValue.DayNumber)
            {
                break;
            }

            var candidate = DateOnly.FromDayNumber(dayNumber);
            var rates = await TryGetAsync(candidate, today, cancellationToken).ConfigureAwait(false);
            if (rates is not null)
            {
                return rates;
            }
        }

        throw new RatesNotFoundException(date, MaxLookbackDays);
    }

    private async Task<ExchangeRates?> TryGetAsync(DateOnly date, DateOnly today, CancellationToken cancellationToken)
    {
        // Курсы за прошедшие дни не меняются, их можно брать из локального кеша.
        // Сегодняшние и будущие ЦБ может обновить, поэтому их всегда запрашиваем заново.
        if (date < today)
        {
            var cached = await cache.GetAsync(date, cancellationToken).ConfigureAwait(false);
            if (cached is not null)
            {
                return cached;
            }
        }

        var rates = await api.GetRatesAsync(date, cancellationToken).ConfigureAwait(false);
        if (rates is not null)
        {
            await cache.SaveAsync(rates, cancellationToken).ConfigureAwait(false);
        }

        return rates;
    }
}
