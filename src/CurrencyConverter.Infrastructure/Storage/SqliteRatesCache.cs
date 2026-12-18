using System.Globalization;
using System.Text.Json;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Shared;

namespace CurrencyConverter.Infrastructure.Storage;

public sealed class SqliteRatesCache(SqliteDatabase database) : IRatesCache
{
    private static string Key(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task<ExchangeRates?> GetAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT json FROM rates WHERE day = $day";
        command.Parameters.AddWithValue("$day", Key(date));

        var json = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ExchangeRates>(json, JsonDefaults.Options);
        }
        catch (JsonException)
        {
            return null; // повреждённая запись = промах кеша
        }
    }

    public async Task SaveAsync(ExchangeRates rates, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO rates (day, json) VALUES ($day, $json)
            ON CONFLICT(day) DO UPDATE SET json = excluded.json
            """;
        command.Parameters.AddWithValue("$day", Key(rates.Date));
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(rates, JsonDefaults.Options));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
