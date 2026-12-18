using System.Net;
using CurrencyConverter.Server;
using CurrencyConverter.Shared;
using CurrencyConverter.Tests.Helpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace CurrencyConverter.Tests;

public class CbrClientTests
{
    private static readonly DateOnly Date = new(2020, 10, 17);

    private const string SampleJson = """
        {
          "Date": "2020-10-17T11:30:00+03:00",
          "Valute": {
            "USD": { "CharCode": "USD", "Nominal": 1,   "Name": "Доллар США",    "Value": 78.5 },
            "JPY": { "CharCode": "JPY", "Nominal": 100, "Name": "Японских иен",  "Value": 74.3 },
            "EUR": { "CharCode": "EUR", "Nominal": 1,   "Name": "Евро",          "Value": 92.1 },
            "BAD": { "CharCode": "BAD", "Nominal": 0,   "Name": "Сломанная",     "Value": 1 }
          }
        }
        """;

    private static (CbrClient Client, StubHttpMessageHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new StubHttpMessageHandler(responder);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://www.cbr-xml-daily.ru/") };
        return (new CbrClient(http), handler);
    }

    [Fact]
    public async Task GetRatesAsync_ParsesRates_AddsRubleFirst_SortsByName_SkipsInvalid()
    {
        var (client, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            // ЦБ отдаёт файл как application/javascript
            Content = new StringContent(SampleJson, System.Text.Encoding.UTF8, "application/javascript")
        });

        var rates = await client.GetRatesAsync(Date, CancellationToken.None);

        Assert.NotNull(rates);
        Assert.Equal(Date, rates.Date);
        Assert.Equal(["RUB", "USD", "EUR", "JPY"], rates.Currencies.Select(c => c.CharCode));
        Assert.Equal(100, rates.Currencies.Single(c => c.CharCode == "JPY").Nominal);
        Assert.Equal("/archive/2020/10/17/daily_json.js", Assert.Single(handler.Requests).AbsolutePath);
    }

    [Fact]
    public async Task GetRatesAsync_NotFound_ReturnsNull()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await client.GetRatesAsync(Date, CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_ServerError_ThrowsUpstreamUnavailable()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<UpstreamUnavailableException>(() => client.GetRatesAsync(Date, CancellationToken.None));
    }

    [Fact]
    public async Task GetRatesAsync_InvalidJson_ThrowsUpstreamUnavailable()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("not json") });

        await Assert.ThrowsAsync<UpstreamUnavailableException>(() => client.GetRatesAsync(Date, CancellationToken.None));
    }
}

public sealed class RatesProxyServiceTests : IDisposable
{
    private static readonly DateOnly Past = new(2020, 10, 10);

    private readonly ICbrClient _client = Substitute.For<ICbrClient>();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    // 17.10.2020 09:00 UTC = 12:00 по Москве
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2020, 10, 17, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _cache.Dispose();

    private RatesProxyService CreateSut() => new(_client, _cache, _time, Options.Create(new RatesCacheOptions()));

    [Fact]
    public async Task GetAsync_SecondCallForSameDate_IsServedFromCache()
    {
        _client.GetRatesAsync(Past, Arg.Any<CancellationToken>()).Returns(TestData.Rates(Past));
        var sut = CreateSut();

        var first = await sut.GetAsync(Past, CancellationToken.None);
        var second = await sut.GetAsync(Past, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Same(first, second);
        _ = _client.ReceivedWithAnyArgs(1).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetAsync_NotFound_IsCachedToo()
    {
        var sut = CreateSut();

        Assert.Null(await sut.GetAsync(Past, CancellationToken.None));
        Assert.Null(await sut.GetAsync(Past, CancellationToken.None));

        _ = _client.ReceivedWithAnyArgs(1).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetAsync_UpstreamFailure_IsNotCached()
    {
        _client.GetRatesAsync(Past, Arg.Any<CancellationToken>()).Returns(
            Task.FromException<ExchangeRates?>(new UpstreamUnavailableException("down")),
            Task.FromResult<ExchangeRates?>(TestData.Rates(Past)));
        var sut = CreateSut();

        await Assert.ThrowsAsync<UpstreamUnavailableException>(() => sut.GetAsync(Past, CancellationToken.None));
        var rates = await sut.GetAsync(Past, CancellationToken.None);

        Assert.NotNull(rates);
        _ = _client.ReceivedWithAnyArgs(2).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetAsync_DifferentDates_AreCachedSeparately()
    {
        var other = Past.AddDays(1);
        _client.GetRatesAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => TestData.Rates(call.Arg<DateOnly>()));
        var sut = CreateSut();

        await sut.GetAsync(Past, CancellationToken.None);
        await sut.GetAsync(other, CancellationToken.None);

        _ = _client.ReceivedWithAnyArgs(2).GetRatesAsync(default, default);
    }

    [Theory]
    [InlineData(1980, 1, 1)]
    [InlineData(2020, 12, 1)]
    public async Task GetAsync_DateOutOfRange_ReturnsNullWithoutCallingUpstream(int year, int month, int day)
    {
        var sut = CreateSut();

        Assert.Null(await sut.GetAsync(new DateOnly(year, month, day), CancellationToken.None));

        _ = _client.DidNotReceiveWithAnyArgs().GetRatesAsync(default, default);
    }
}
