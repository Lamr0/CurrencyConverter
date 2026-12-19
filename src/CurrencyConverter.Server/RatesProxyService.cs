using System.Globalization;
using CurrencyConverter.Shared;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;

namespace CurrencyConverter.Server;

public sealed class RatesProxyService(
    ICbrClient client,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<RatesCacheOptions> options)
{
    public static readonly DateOnly MinSupportedDate = new(1992, 7, 1);

    private const int MaxDaysAhead = 2;
    private static readonly TimeSpan MoscowOffset = TimeSpan.FromHours(3);
    
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    
    private sealed record CacheEntry(ExchangeRates? Rates);

    public async Task<ExchangeRates?> GetAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(MoscowOffset).DateTime);
        
        if (date < MinSupportedDate || date > today.AddDays(MaxDaysAhead))
        {
            return null;
        }

        var key = $"rates:{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        var gate = Locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var entry = await cache.GetOrCreateAsync(key, async cacheEntry =>
            {
                var rates = await client.GetRatesAsync(date, cancellationToken);
                cacheEntry.AbsoluteExpirationRelativeToNow = SelectTtl(rates is not null, date < today);
                return new CacheEntry(rates);
            });

            return entry?.Rates;
        }
        finally
        {
            gate.Release();
        }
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
