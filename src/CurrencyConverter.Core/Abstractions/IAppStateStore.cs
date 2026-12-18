using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Abstractions;

/// <summary>Хранилище состояния приложения: дата, валюты и введённые значения.</summary>
public interface IAppStateStore
{
    Task<AppState?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppState state, CancellationToken cancellationToken = default);
}
