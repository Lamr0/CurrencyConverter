using System.Text.Json.Serialization;

namespace CurrencyConverter.Shared;


public sealed record Currency(string CharCode, string Name, int Nominal, decimal Value)
{
    public static Currency Rub { get; } = new("RUB", "Российский рубль", 1, 1m);
    
    [JsonIgnore]
    public decimal RubPerUnit => Value / Nominal;

    [JsonIgnore]
    public string DisplayName => $"{Name} ({CharCode})";
}
