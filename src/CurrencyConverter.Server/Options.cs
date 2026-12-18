namespace CurrencyConverter.Server;

public sealed class CbrOptions
{
    public const string SectionName = "Cbr";

    public string BaseUrl { get; set; } = "https://www.cbr-xml-daily.ru/";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}

public sealed class RatesCacheOptions
{
    public const string SectionName = "RatesCache";

    /// <summary>Как долго хранить курсы за прошедшие дни (они не меняются).</summary>
    public TimeSpan HistoricalTtl { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Как долго хранить курсы на сегодня/будущее (ЦБ может их обновить).</summary>
    public TimeSpan CurrentTtl { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Как долго помнить, что на прошедшую дату курсов нет.</summary>
    public TimeSpan NotFoundTtl { get; set; } = TimeSpan.FromHours(1);
}
