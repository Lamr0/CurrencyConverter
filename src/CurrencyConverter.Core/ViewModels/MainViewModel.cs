using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;
using CurrencyConverter.Shared;
using Microsoft.Extensions.Logging;

namespace CurrencyConverter.Core.ViewModels;

/// <summary>
/// ViewModel главного окна. Не знает ни про WPF, ни про сеть, ни про SQLite:
/// все зависимости приходят через интерфейсы, поэтому её можно тестировать с моками.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    /// <summary>Пауза после последнего изменения, по истечении которой состояние сохраняется.</summary>
    public static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private const string DefaultFromCode = "RUB";
    private const string DefaultToCode = "USD";

    private readonly IRatesService _ratesService;
    private readonly IAppStateStore _stateStore;
    private readonly TimeProvider _timeProvider;
    private readonly CultureInfo _culture;
    private readonly ILogger<MainViewModel> _logger;

    private IReadOnlyList<Currency> _currencies = [];
    private DateTime? _selectedDate;
    private string? _fromCode;
    private string? _toCode;
    private string _fromAmount = "1";
    private string _toAmount = string.Empty;
    private AmountField _lastEdited = AmountField.From;
    private string? _rateInfo;
    private string? _errorMessage;
    private bool _isBusy;

    private bool _isUpdating;      // true, пока мы сами меняем свойства: реагировать на них не нужно
    private bool _isInitialized;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _saveCts;

    public MainViewModel(
        IRatesService ratesService,
        IAppStateStore stateStore,
        TimeProvider timeProvider,
        CultureInfo culture,
        ILogger<MainViewModel> logger)
    {
        _ratesService = ratesService;
        _stateStore = stateStore;
        _timeProvider = timeProvider;
        _culture = culture;
        _logger = logger;
        _selectedDate = timeProvider.GetLocalNow().Date;
    }

    /// <summary>Задача текущей загрузки курсов. Нужна, чтобы тесты могли дождаться её завершения.</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<Currency> Currencies
    {
        get => _currencies;
        private set => SetProperty(ref _currencies, value);
    }

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (!SetProperty(ref _selectedDate, value?.Date) || _isUpdating || value is null)
            {
                return;
            }

            ScheduleSave();
            LoadTask = LoadRatesAsync();
        }
    }

    public string? FromCode
    {
        get => _fromCode;
        set
        {
            if (!SetProperty(ref _fromCode, value) || _isUpdating)
            {
                return;
            }

            Recalculate();
            ScheduleSave();
        }
    }

    public string? ToCode
    {
        get => _toCode;
        set
        {
            if (!SetProperty(ref _toCode, value) || _isUpdating)
            {
                return;
            }

            Recalculate();
            ScheduleSave();
        }
    }

    public string FromAmount
    {
        get => _fromAmount;
        set
        {
            if (!SetProperty(ref _fromAmount, value ?? string.Empty) || _isUpdating)
            {
                return;
            }

            _lastEdited = AmountField.From;
            Recalculate();
            ScheduleSave();
        }
    }

    public string ToAmount
    {
        get => _toAmount;
        set
        {
            if (!SetProperty(ref _toAmount, value ?? string.Empty) || _isUpdating)
            {
                return;
            }

            _lastEdited = AmountField.To;
            Recalculate();
            ScheduleSave();
        }
    }

    /// <summary>Подпись под датой: "Курс на 17 октября 2020" (+ пояснение, если нашли курс на другую дату).</summary>
    public string? RateInfo
    {
        get => _rateInfo;
        private set => SetProperty(ref _rateInfo, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_errorMessage);

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    /// <summary>Восстанавливает сохранённое состояние и загружает курсы. Вызывается один раз при старте.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        AppState? state = null;
        try
        {
            state = await _stateStore.LoadAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Не удалось прочитать сохранённое состояние, используем значения по умолчанию.");
        }

        var was = _isUpdating;
        _isUpdating = true;
        try
        {
            if (state?.Date is { } date)
            {
                SelectedDate = date.ToDateTime(TimeOnly.MinValue);
            }

            FromCode = state?.FromCode ?? DefaultFromCode;
            ToCode = state?.ToCode ?? DefaultToCode;
            FromAmount = state?.FromAmount ?? "1";
            ToAmount = state?.ToAmount ?? string.Empty;
            _lastEdited = state?.LastEdited ?? AmountField.From;
        }
        finally
        {
            _isUpdating = was;
        }

        _isInitialized = true;
        LoadTask = LoadRatesAsync();
        await LoadTask;
    }

    /// <summary>Немедленно сохраняет состояние (например, при закрытии окна).</summary>
    public async Task FlushStateAsync(CancellationToken cancellationToken = default)
    {
        CancelPendingSave();
        if (!_isInitialized)
        {
            return;
        }

        await _stateStore.SaveAsync(CaptureState(), cancellationToken).ConfigureAwait(false);
    }

    private async Task LoadRatesAsync()
    {
        if (SelectedDate is not { } selected)
        {
            return;
        }

        var requested = DateOnly.FromDateTime(selected);

        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            var rates = await _ratesService.GetRatesAsync(requested, cts.Token);
            if (cts.IsCancellationRequested)
            {
                return; // пока грузили, пользователь выбрал другую дату
            }

            ApplyRates(requested, rates);
            ScheduleSave();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (RatesException ex)
        {
            if (!cts.IsCancellationRequested)
            {
                ShowError(ex.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Непредвиденная ошибка при получении курсов.");
            if (!cts.IsCancellationRequested)
            {
                ShowError("Произошла непредвиденная ошибка при получении курсов.");
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts))
            {
                IsBusy = false;
            }
        }
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        RateInfo = null;
    }

    private void ApplyRates(DateOnly requested, ExchangeRates rates)
    {
        var preferredFrom = FromCode ?? DefaultFromCode;
        var preferredTo = ToCode ?? DefaultToCode;

        var was = _isUpdating;
        _isUpdating = true;
        try
        {
            // При смене списка ComboBox сбрасывает выбор (и пишет null в FromCode/ToCode),
            // поэтому коды выставляем заново уже после смены списка.
            Currencies = rates.Currencies;
            FromCode = Resolve(preferredFrom, DefaultFromCode);
            ToCode = Resolve(preferredTo, DefaultToCode);
        }
        finally
        {
            _isUpdating = was;
        }

        // Принудительно обновляем ComboBox'ы, даже если значение кодов не изменилось.
        OnPropertyChanged(nameof(FromCode));
        OnPropertyChanged(nameof(ToCode));

        RateInfo = BuildRateInfo(requested, rates.Date);
        Recalculate();
    }

    private string BuildRateInfo(DateOnly requested, DateOnly actual)
    {
        var actualText = actual.ToString("d MMMM yyyy", _culture);
        return requested == actual
            ? $"Курс на {actualText}"
            : $"Курс на {actualText} (на {requested.ToString("d MMMM yyyy", _culture)} курсы не найдены)";
    }

    /// <summary>Если выбранной валюты нет в списке на эту дату, берём валюту по умолчанию, иначе первую в списке.</summary>
    private string? Resolve(string preferred, string fallback)
    {
        if (Has(preferred))
        {
            return preferred;
        }

        if (Has(fallback))
        {
            return fallback;
        }

        return _currencies.Count > 0 ? _currencies[0].CharCode : null;
    }

    private bool Has(string code) => _currencies.Any(c => c.CharCode == code);

    private Currency? Find(string? code) =>
        code is null ? null : _currencies.FirstOrDefault(c => c.CharCode == code);

    /// <summary>Пересчитывает поле, которое пользователь менял НЕ последним.</summary>
    private void Recalculate()
    {
        var from = Find(FromCode);
        var to = Find(ToCode);
        if (from is null || to is null || from.RubPerUnit <= 0 || to.RubPerUnit <= 0)
        {
            return;
        }

        var rate = from.RubPerUnit / to.RubPerUnit; // сколько единиц "to" в одной единице "from"

        var was = _isUpdating;
        _isUpdating = true;
        try
        {
            if (_lastEdited == AmountField.From)
            {
                ToAmount = ConvertAmount(FromAmount, rate);
            }
            else
            {
                FromAmount = ConvertAmount(ToAmount, 1 / rate);
            }
        }
        finally
        {
            _isUpdating = was;
        }
    }

    private string ConvertAmount(string input, decimal factor)
    {
        if (!AmountFormat.TryParse(input, out var amount))
        {
            return string.Empty;
        }

        try
        {
            return AmountFormat.Format(amount * factor, _culture);
        }
        catch (OverflowException)
        {
            return string.Empty;
        }
    }

    private AppState CaptureState() => new(
        SelectedDate is { } d ? DateOnly.FromDateTime(d) : null,
        FromCode,
        ToCode,
        FromAmount,
        ToAmount,
        _lastEdited);

    // Сохраняем не на каждое нажатие клавиши, а через паузу после последнего изменения (debounce).
    private void ScheduleSave()
    {
        if (!_isInitialized)
        {
            return;
        }

        CancelPendingSave();
        var cts = _saveCts = new CancellationTokenSource();
        _ = SaveAfterDelayAsync(cts.Token);
    }

    private async Task SaveAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SaveDelay, _timeProvider, cancellationToken);
            await _stateStore.SaveAsync(CaptureState(), cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не удалось сохранить состояние приложения.");
        }
    }

    private void CancelPendingSave()
    {
        _saveCts?.Cancel();
        _saveCts?.Dispose();
        _saveCts = null;
    }
}
