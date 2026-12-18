using System.Net;
using System.Net.Http.Json;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Infrastructure.Http;
using CurrencyConverter.Infrastructure.Storage;
using CurrencyConverter.Tests.Helpers;

namespace CurrencyConverter.Tests;

public class HttpRatesApiTests
{
    private static readonly DateOnly Date = new(2020, 10, 17);

    private static HttpRatesApi CreateApi(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/") });

    [Fact]
    public async Task GetRatesAsync_Success_ReturnsRatesAndRequestsCorrectUrl()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(TestData.Rates(Date))
        });

        var rates = await CreateApi(handler).GetRatesAsync(Date);

        Assert.NotNull(rates);
        Assert.Equal(Date, rates.Date);
        Assert.Equal(4, rates.Currencies.Count);
        Assert.Equal("/api/rates/2020-10-17", Assert.Single(handler.Requests).AbsolutePath);
    }

    [Fact]
    public async Task GetRatesAsync_NotFound_ReturnsNull()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await CreateApi(handler).GetRatesAsync(Date));
    }

    [Fact]
    public async Task GetRatesAsync_ServerError_ThrowsRatesUnavailable()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway));

        await Assert.ThrowsAsync<RatesUnavailableException>(() => CreateApi(handler).GetRatesAsync(Date));
    }

    [Fact]
    public async Task GetRatesAsync_NetworkFailure_ThrowsRatesUnavailable()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("boom"));

        await Assert.ThrowsAsync<RatesUnavailableException>(() => CreateApi(handler).GetRatesAsync(Date));
    }

    [Fact]
    public async Task GetRatesAsync_GarbageBody_ThrowsRatesUnavailable()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>oops</html>", System.Text.Encoding.UTF8, "application/json")
        });

        await Assert.ThrowsAsync<RatesUnavailableException>(() => CreateApi(handler).GetRatesAsync(Date));
    }
}

public sealed class SqliteStorageTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cc-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteDatabase _database;

    public SqliteStorageTests()
    {
        _database = new SqliteDatabase(Path.Combine(_directory, "test.db"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task RatesCache_MissingDate_ReturnsNull()
    {
        var cache = new SqliteRatesCache(_database);

        Assert.Null(await cache.GetAsync(new DateOnly(2020, 1, 1)));
    }

    [Fact]
    public async Task RatesCache_SaveThenGet_RoundTrips()
    {
        var cache = new SqliteRatesCache(_database);
        var date = new DateOnly(2020, 10, 17);

        await cache.SaveAsync(TestData.Rates(date));
        var loaded = await cache.GetAsync(date);

        Assert.NotNull(loaded);
        Assert.Equal(date, loaded.Date);
        Assert.Equal(4, loaded.Currencies.Count);
        Assert.Equal("JPY", loaded.Currencies[3].CharCode);
        Assert.Equal(100, loaded.Currencies[3].Nominal);
        Assert.Equal(50m, loaded.Currencies[3].Value);
    }

    [Fact]
    public async Task RatesCache_SaveTwice_OverwritesExisting()
    {
        var cache = new SqliteRatesCache(_database);
        var date = new DateOnly(2020, 10, 17);

        await cache.SaveAsync(TestData.Rates(date));
        await cache.SaveAsync(new CurrencyConverter.Shared.ExchangeRates(date, [CurrencyConverter.Shared.Currency.Rub]));

        var loaded = await cache.GetAsync(date);
        Assert.Single(loaded!.Currencies);
    }

    [Fact]
    public async Task AppStateStore_Empty_ReturnsNull()
    {
        Assert.Null(await new SqliteAppStateStore(_database).LoadAsync());
    }

    [Fact]
    public async Task AppStateStore_SaveThenLoad_RoundTripsAndOverwrites()
    {
        var store = new SqliteAppStateStore(_database);
        var first = new AppState(new DateOnly(2020, 10, 17), "RUB", "BGN", "1", "46,71", AmountField.To);
        var second = first with { FromAmount = "5", LastEdited = AmountField.From };

        await store.SaveAsync(first);
        Assert.Equal(first, await store.LoadAsync());

        await store.SaveAsync(second);
        Assert.Equal(second, await store.LoadAsync());
    }
}
