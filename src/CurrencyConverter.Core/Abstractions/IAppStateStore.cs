using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Abstractions;


public interface IAppStateStore
{
    Task<AppState?> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(AppState state, CancellationToken cancellationToken = default);
}
