using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;
using CurrencyConverter.Shared;
using Microsoft.Extensions.Logging;

namespace CurrencyConverter.Core.ViewModels;


public sealed class MainViewModel : ObservableObject
{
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

    private bool _isUpdating;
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

    
    public async Task FlushStateAsync(CancellationToken cancellationToken = default)
    {
        CancelPendingSave();
        if (!_isInitialized)
        {
            return;
        }

        await _stateStore.SaveAsync(CaptureState(), cancellationToken).ConfigureAwait(false);
    }

    private async Task LoadRatesAsync()//отменяет прошлый запрос и устаревший ответ игнорируется 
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
                return;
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
            
            Currencies = rates.Currencies;
            FromCode = Resolve(preferredFrom, DefaultFromCode);
            ToCode = Resolve(preferredTo, DefaultToCode);
        }
        finally
        {
            _isUpdating = was;
        }
        
        OnPropertyChanged(nameof(FromCode));
        OnPropertyChanged(nameof(ToCode));

        RateInfo = BuildRateInfo(requested, rates.Date);
        Recalculate();
    }

    private string BuildRateInfo(DateOnly requested, DateOnly actual) //собирает надписи на экране
    {
        var actualText = actual.ToString("d MMMM yyyy", _culture);
        return requested == actual
            ? $"Курс на {actualText}"
            : $"Курс на {actualText} (на {requested.ToString("d MMMM yyyy", _culture)} курсы не найдены)";
    }
    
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

    
    private void Recalculate()//курсы пары, если меняли верхнее поле считаем нижнее и наоборот
    {
        var from = Find(FromCode);
        var to = Find(ToCode);
        if (from is null || to is null || from.RubPerUnit <= 0 || to.RubPerUnit <= 0)
        {
            return;
        }

        var rate = from.RubPerUnit / to.RubPerUnit;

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
    
    private void ScheduleSave()//сохранаяет состояние каждые 500мс, а не каждое нажатие клавиши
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
