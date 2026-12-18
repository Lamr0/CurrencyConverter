using System.Net;
using System.Text.Json;
using CurrencyConverter.Shared;

namespace CurrencyConverter.Server;

public interface ICbrClient
{
    /// <summary>Курсы ЦБ на дату или null, если на эту дату их нет.</summary>
    Task<ExchangeRates?> GetRatesAsync(DateOnly date, CancellationToken cancellationToken);
}

/// <summary>ЦБ (или сеть до него) недоступен, либо ответил мусором.</summary>
public sealed class UpstreamUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>Клиент https://www.cbr-xml-daily.ru/ (архив курсов по датам).</summary>
public sealed class CbrClient(HttpClient httpClient) : ICbrClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ExchangeRates?> GetRatesAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var path = $"archive/{date.Year:D4}/{date.Month:D2}/{date.Day:D2}/daily_json.js";

        try
        {
            using var response = await httpClient.GetAsync(path, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();

            // Файл отдаётся как application/javascript, поэтому ReadFromJsonAsync не подходит.
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var dto = await JsonSerializer.DeserializeAsync<CbrDailyResponse>(stream, JsonOptions, cancellationToken);

            if (dto?.Valute is not { Count: > 0 })
            {
                throw new UpstreamUnavailableException("ЦБ вернул пустой список валют.");
            }

            var currencies = new List<Currency> { Currency.Rub };
            currencies.AddRange(dto.Valute.Values
                .Where(v => !string.IsNullOrWhiteSpace(v.CharCode) && v.Nominal > 0 && v.Value > 0)
                .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .Select(v => new Currency(v.CharCode, v.Name, v.Nominal, v.Value)));

            return new ExchangeRates(date, currencies);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or JsonException ||
            (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new UpstreamUnavailableException("Не удалось получить курсы от ЦБ.", ex);
        }
    }

    private sealed class CbrDailyResponse
    {
        public Dictionary<string, CbrValute>? Valute { get; set; }
    }

    private sealed class CbrValute
    {
        public string CharCode { get; set; } = string.Empty;

        public int Nominal { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal Value { get; set; }
    }
}
