using System.Globalization;
using CurrencyConverter.Shared;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CurrencyConverter.Server;

/// <summary>Кеширующая прослойка между клиентами и cbr-xml-daily.ru.</summary>
public sealed class RatesProxyService(
    ICbrClient client,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<RatesCacheOptions> options)
{
    public static readonly DateOnly MinSupportedDate = new(1992, 7, 1);

    private const int MaxDaysAhead = 2;
    private static readonly TimeSpan MoscowOffset = TimeSpan.FromHours(3);

    // Обёртка нужна, чтобы кешировать и отрицательный результат ("на эту дату курсов нет").
    private sealed record CacheEntry(ExchangeRates? Rates);

    public async Task<ExchangeRates?> GetAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(MoscowOffset).DateTime);

        // Не гоняем ЦБ по заведомо бессмысленным датам.
        if (date < MinSupportedDate || date > today.AddDays(MaxDaysAhead))
        {
            return null;
        }

        var key = $"rates:{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        var entry = await cache.GetOrCreateAsync(key, async cacheEntry =>
        {
            var rates = await client.GetRatesAsync(date, cancellationToken);
            cacheEntry.AbsoluteExpirationRelativeToNow = SelectTtl(rates is not null, date < today);
            return new CacheEntry(rates);
        });

        return entry?.Rates;
    }

    private TimeSpan SelectTtl(bool found, bool isPast)
    {
        var o = options.Value;
        if (!isPast)
        {
            return o.CurrentTtl;
        }

        return found ? o.HistoricalTtl : o.NotFoundTtl;
    }
}
