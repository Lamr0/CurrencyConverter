using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Exceptions;
using CurrencyConverter.Shared;

namespace CurrencyConverter.Infrastructure.Http;

/// <summary>Клиент нашего веб-сервера (а не напрямую cbr-xml-daily.ru).</summary>
public sealed class HttpRatesApi(HttpClient httpClient) : IRatesApi
{
    public async Task<ExchangeRates?> GetRatesAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var path = $"api/rates/{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

        try
        {
            using var response = await httpClient.GetAsync(path, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new RatesUnavailableException($"Сервер курсов вернул ошибку {(int)response.StatusCode}.");
            }

            var rates = await response.Content.ReadFromJsonAsync<ExchangeRates>(cancellationToken).ConfigureAwait(false);
            return rates ?? throw new RatesUnavailableException("Сервер курсов вернул пустой ответ.");
        }
        catch (HttpRequestException ex)
        {
            throw new RatesUnavailableException("Нет связи с сервером курсов. Проверьте, что он запущен.", ex);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new RatesUnavailableException("Сервер курсов вернул ответ в неожиданном формате.", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RatesUnavailableException("Сервер курсов не ответил вовремя.", ex);
        }
    }
}
