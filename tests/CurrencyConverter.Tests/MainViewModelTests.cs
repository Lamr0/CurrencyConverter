using System.Globalization;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.ViewModels;
using CurrencyConverter.Shared;
using CurrencyConverter.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace CurrencyConverter.Tests;

/// <summary>
/// Тесты ViewModel. Сервис курсов и хранилище состояния заменены моками (NSubstitute):
/// сеть и SQLite не нужны, тесты быстрые и детерминированные.
/// </summary>
public class MainViewModelTests
{
    private static readonly CultureInfo Ru = new("ru-RU");
    private static readonly DateOnly Today = new(2020, 10, 17);

    private readonly IRatesService _ratesService = Substitute.For<IRatesService>();
    private readonly IAppStateStore _stateStore = Substitute.For<IAppStateStore>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2020, 10, 17, 12, 0, 0, TimeSpan.Zero));

    public MainViewModelTests()
    {
        _ratesService.GetRatesAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => TestData.Rates(call.Arg<DateOnly>()));
        _stateStore.LoadAsync(Arg.Any<CancellationToken>()).Returns((AppState?)null);
    }

    private MainViewModel CreateSut() =>
        new(_ratesService, _stateStore, _time, Ru, NullLogger<MainViewModel>.Instance);

    private async Task<MainViewModel> CreateInitializedAsync()
    {
        var sut = CreateSut();
        await sut.InitializeAsync();
        return sut;
    }

    private static DateTime At(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);

    [Fact]
    public async Task InitializeAsync_NoSavedState_LoadsTodayRatesAndConvertsDefaultAmount()
    {
        var sut = await CreateInitializedAsync();

        Assert.Equal(new DateTime(2020, 10, 17), sut.SelectedDate);
        Assert.Equal(4, sut.Currencies.Count);
        Assert.Equal("RUB", sut.FromCode);
        Assert.Equal("USD", sut.ToCode);
        Assert.Equal("1", sut.FromAmount);
        Assert.Equal("0,0125", sut.ToAmount);
        Assert.Equal("Курс на 17 октября 2020", sut.RateInfo);
        Assert.False(sut.HasError);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task InitializeAsync_WithSavedState_RestoresDateCurrenciesAndAmounts()
    {
        var savedDate = new DateOnly(2020, 10, 1);
        _stateStore.LoadAsync(Arg.Any<CancellationToken>())
            .Returns(new AppState(savedDate, "EUR", "USD", "10", "", AmountField.From));

        var sut = await CreateInitializedAsync();

        _ = _ratesService.Received(1).GetRatesAsync(savedDate, Arg.Any<CancellationToken>());
        Assert.Equal("EUR", sut.FromCode);
        Assert.Equal("USD", sut.ToCode);
        Assert.Equal("10", sut.FromAmount);
        Assert.Equal("12,5", sut.ToAmount);
    }

    [Fact]
    public async Task InitializeAsync_StateStoreFails_FallsBackToDefaults()
    {
        _stateStore.LoadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db"));

        var sut = await CreateInitializedAsync();

        Assert.Equal("RUB", sut.FromCode);
        Assert.False(sut.HasError);
    }

    [Fact]
    public async Task ChangingFromAmount_RecalculatesToAmount()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.ToCode = "USD";

        sut.FromAmount = "10";

        Assert.Equal("12,5", sut.ToAmount);
    }

    [Fact]
    public async Task ChangingToAmount_RecalculatesFromAmount()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.ToCode = "USD";

        sut.ToAmount = "5";

        Assert.Equal("4", sut.FromAmount);
    }

    [Fact]
    public async Task DotIsAcceptedAsDecimalSeparator()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.ToCode = "USD";

        sut.FromAmount = "1.5";

        Assert.Equal("1,875", sut.ToAmount);
    }

    [Fact]
    public async Task NominalGreaterThanOne_IsTakenIntoAccount()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "JPY";
        sut.ToCode = "RUB";

        sut.FromAmount = "100";

        Assert.Equal("50", sut.ToAmount);
    }

    [Fact]
    public async Task InvalidAmount_ClearsOtherField()
    {
        var sut = await CreateInitializedAsync();

        sut.FromAmount = "abc";

        Assert.Equal(string.Empty, sut.ToAmount);
    }

    [Fact]
    public async Task ChangingCurrency_RecalculatesFromLastEditedField()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.ToCode = "USD";
        sut.ToAmount = "5";          // последним менялось нижнее поле

        sut.ToCode = "RUB";          // 5 RUB -> EUR

        Assert.Equal("0,05", sut.FromAmount);
        Assert.Equal("5", sut.ToAmount);
    }

    [Fact]
    public async Task ChangingCurrency_AfterEditingTopField_RecalculatesBottomField()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.FromAmount = "10";

        sut.ToCode = "RUB";

        Assert.Equal("1000", sut.ToAmount);
    }

    [Fact]
    public async Task ChangingDate_LoadsRatesForNewDateAndRecalculates()
    {
        var newDate = new DateOnly(2020, 10, 10);
        _ratesService.GetRatesAsync(newDate, Arg.Any<CancellationToken>()).Returns(new ExchangeRates(newDate,
        [
            Currency.Rub,
            new Currency("USD", "Доллар США", 1, 100m)
        ]));
        var sut = await CreateInitializedAsync();

        sut.SelectedDate = At(newDate);
        await sut.LoadTask;

        _ = _ratesService.Received(1).GetRatesAsync(newDate, Arg.Any<CancellationToken>());
        Assert.Equal(2, sut.Currencies.Count);
        Assert.Equal("0,01", sut.ToAmount);
        Assert.Equal("Курс на 10 октября 2020", sut.RateInfo);
    }

    [Fact]
    public async Task RatesFoundOnEarlierDate_HintTellsWhichDateWasUsed()
    {
        var requested = new DateOnly(2020, 10, 18);
        var actual = new DateOnly(2020, 10, 16);
        _ratesService.GetRatesAsync(requested, Arg.Any<CancellationToken>()).Returns(TestData.Rates(actual));
        var sut = await CreateInitializedAsync();

        sut.SelectedDate = At(requested);
        await sut.LoadTask;

        Assert.Equal("Курс на 16 октября 2020 (на 18 октября 2020 курсы не найдены)", sut.RateInfo);
    }

    [Fact]
    public async Task SelectedCurrencyMissingOnNewDate_FallsBackToDefaults()
    {
        var oldDate = new DateOnly(1999, 1, 1);
        _ratesService.GetRatesAsync(oldDate, Arg.Any<CancellationToken>()).Returns(new ExchangeRates(oldDate,
        [
            Currency.Rub,
            new Currency("USD", "Доллар США", 1, 20m)
        ]));
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";

        sut.SelectedDate = At(oldDate);
        await sut.LoadTask;

        Assert.Equal("RUB", sut.FromCode);
        Assert.Equal("USD", sut.ToCode);
    }

    [Fact]
    public async Task RatesNotFound_ShowsError()
    {
        var date = new DateOnly(1900, 1, 1);
        var error = new RatesNotFoundException(date, 30);
        _ratesService.GetRatesAsync(date, Arg.Any<CancellationToken>()).ThrowsAsync(error);
        var sut = await CreateInitializedAsync();

        sut.SelectedDate = At(date);
        await sut.LoadTask;

        Assert.True(sut.HasError);
        Assert.Equal(error.Message, sut.ErrorMessage);
        Assert.Null(sut.RateInfo);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task ServerUnavailable_ShowsError_AndNextSuccessClearsIt()
    {
        var date = new DateOnly(2020, 10, 5);
        _ratesService.GetRatesAsync(date, Arg.Any<CancellationToken>())
            .ThrowsAsync(new RatesUnavailableException("Нет связи с сервером курсов."));
        var sut = await CreateInitializedAsync();

        sut.SelectedDate = At(date);
        await sut.LoadTask;
        Assert.Equal("Нет связи с сервером курсов.", sut.ErrorMessage);

        sut.SelectedDate = At(Today);
        await sut.LoadTask;
        Assert.False(sut.HasError);
        Assert.NotNull(sut.RateInfo);
    }

    [Fact]
    public async Task UnexpectedException_ShowsGenericError()
    {
        var date = new DateOnly(2020, 10, 6);
        _ratesService.GetRatesAsync(date, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        var sut = await CreateInitializedAsync();

        sut.SelectedDate = At(date);
        await sut.LoadTask;

        Assert.True(sut.HasError);
    }

    [Fact]
    public async Task OutdatedResponse_IsIgnored_WhenDateChangedAgain()
    {
        var sut = await CreateInitializedAsync();
        var first = new DateOnly(2020, 10, 1);
        var second = new DateOnly(2020, 10, 2);
        var slow = new TaskCompletionSource<ExchangeRates>();
        _ratesService.GetRatesAsync(first, Arg.Any<CancellationToken>()).Returns(slow.Task);

        sut.SelectedDate = At(first);
        var firstLoad = sut.LoadTask;
        sut.SelectedDate = At(second);
        await sut.LoadTask;

        slow.SetResult(TestData.Rates(first));   // ответ на первый запрос пришёл с опозданием
        await firstLoad;

        Assert.Equal("Курс на 2 октября 2020", sut.RateInfo);
        Assert.False(sut.IsBusy);
    }

    [Fact]
    public async Task EditingAmount_SavesStateOnlyAfterDebounceDelay()
    {
        var sut = await CreateInitializedAsync();
        var saved = new TaskCompletionSource<AppState>(TaskCreationOptions.RunContinuationsAsynchronously);
        _stateStore.SaveAsync(Arg.Any<AppState>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                saved.TrySetResult(call.Arg<AppState>());
                return Task.CompletedTask;
            });

        sut.FromAmount = "10";
        sut.FromAmount = "20";

        _time.Advance(MainViewModel.SaveDelay - TimeSpan.FromMilliseconds(1));
        Assert.False(saved.Task.IsCompleted);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        var state = await saved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("20", state.FromAmount);
        Assert.Equal(Today, state.Date);
        Assert.Equal("RUB", state.FromCode);
        Assert.Equal("USD", state.ToCode);
        Assert.Equal(AmountField.From, state.LastEdited);
    }

    [Fact]
    public async Task FlushStateAsync_SavesImmediately()
    {
        var sut = await CreateInitializedAsync();
        sut.FromCode = "EUR";
        sut.ToAmount = "5";

        await sut.FlushStateAsync();

        _ = _stateStore.Received(1).SaveAsync(
            Arg.Is<AppState>(s => s.FromCode == "EUR" && s.ToAmount == "5" && s.LastEdited == AmountField.To),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FlushStateAsync_BeforeInitialization_DoesNotOverwriteSavedState()
    {
        var sut = CreateSut();

        await sut.FlushStateAsync();

        _ = _stateStore.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }
}
