using System.Text.Json;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Infrastructure.Storage;

public sealed class SqliteAppStateStore(SqliteDatabase database) : IAppStateStore
{
    private const string StateKey = "state";

    public async Task<AppState?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM app_state WHERE name = $name";
        command.Parameters.AddWithValue("$name", StateKey);

        var json = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AppState>(json, JsonDefaults.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task SaveAsync(AppState state, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO app_state (name, value) VALUES ($name, $value)
            ON CONFLICT(name) DO UPDATE SET value = excluded.value
            """;
        command.Parameters.AddWithValue("$name", StateKey);
        command.Parameters.AddWithValue("$value", JsonSerializer.Serialize(state, JsonDefaults.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
