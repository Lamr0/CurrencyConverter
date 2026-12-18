using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Core.Services;
using CurrencyConverter.Shared;
using CurrencyConverter.Tests.Helpers;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace CurrencyConverter.Tests;

public class RatesServiceTests
{
    private static readonly DateOnly Today = new(2020, 10, 17);

    private readonly IRatesApi _api = Substitute.For<IRatesApi>();
    private readonly IRatesCache _cache = Substitute.For<IRatesCache>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2020, 10, 17, 12, 0, 0, TimeSpan.Zero));

    private RatesService CreateSut() => new(_api, _cache, _time);

    [Fact]
    public async Task GetRatesAsync_RatesExistOnDate_ReturnsThem()
    {
        _api.GetRatesAsync(Today, Arg.Any<CancellationToken>()).Returns(TestData.Rates(Today));

        var result = await CreateSut().GetRatesAsync(Today);

        Assert.Equal(Today, result.Date);
        _ = _api.ReceivedWithAnyArgs(1).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetRatesAsync_NoRatesOnDate_WalksBackToNearestDate()
    {
        var found = Today.AddDays(-2);
        _api.GetRatesAsync(found, Arg.Any<CancellationToken>()).Returns(TestData.Rates(found));

        var result = await CreateSut().GetRatesAsync(Today);

        Assert.Equal(found, result.Date);
        _ = _api.ReceivedWithAnyArgs(3).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetRatesAsync_NothingFound_ThrowsRatesNotFound()
    {
        await Assert.ThrowsAsync<RatesNotFoundException>(() => CreateSut().GetRatesAsync(Today));

        _ = _api.ReceivedWithAnyArgs(RatesService.MaxLookbackDays + 1).GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetRatesAsync_PastDateInCache_DoesNotCallApi()
    {
        var past = Today.AddDays(-5);
        _cache.GetAsync(past, Arg.Any<CancellationToken>()).Returns(TestData.Rates(past));

        var result = await CreateSut().GetRatesAsync(past);

        Assert.Equal(past, result.Date);
        _ = _api.DidNotReceiveWithAnyArgs().GetRatesAsync(default, default);
    }

    [Fact]
    public async Task GetRatesAsync_Today_BypassesCacheAndSavesResult()
    {
        var rates = TestData.Rates(Today);
        _api.GetRatesAsync(Today, Arg.Any<CancellationToken>()).Returns(rates);

        await CreateSut().GetRatesAsync(Today);

        _ = _cache.DidNotReceiveWithAnyArgs().GetAsync(default, default);
        _ = _cache.Received(1).SaveAsync(rates, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetRatesAsync_PastDateFromApi_IsSavedToCache()
    {
        var past = Today.AddDays(-3);
        var rates = TestData.Rates(past);
        _api.GetRatesAsync(past, Arg.Any<CancellationToken>()).Returns(rates);

        await CreateSut().GetRatesAsync(past);

        _ = _cache.Received(1).SaveAsync(rates, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetRatesAsync_ApiUnavailable_PropagatesException()
    {
        _api.GetRatesAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RatesUnavailableException("нет сети"));

        await Assert.ThrowsAsync<RatesUnavailableException>(() => CreateSut().GetRatesAsync(Today));
    }

    [Fact]
    public async Task GetRatesAsync_CancelledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSut().GetRatesAsync(Today, cts.Token));
    }
}
