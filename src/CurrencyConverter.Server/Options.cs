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
    
    public TimeSpan HistoricalTtl { get; set; } = TimeSpan.FromHours(12);
    
    public TimeSpan CurrentTtl { get; set; } = TimeSpan.FromMinutes(5);
    
    public TimeSpan NotFoundTtl { get; set; } = TimeSpan.FromHours(1);
}
