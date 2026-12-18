using System.Text.Json.Serialization;

namespace CurrencyConverter.Shared;

/// <summary>Валюта и её курс к рублю (так, как его отдаёт ЦБ: Value рублей за Nominal единиц).</summary>
public sealed record Currency(string CharCode, string Name, int Nominal, decimal Value)
{
    /// <summary>Рубль в списке ЦБ отсутствует, поэтому добавляем его сами.</summary>
    public static Currency Rub { get; } = new("RUB", "Российский рубль", 1, 1m);

    /// <summary>Стоимость одной единицы валюты в рублях.</summary>
    [JsonIgnore]
    public decimal RubPerUnit => Value / Nominal;

    [JsonIgnore]
    public string DisplayName => $"{Name} ({CharCode})";
}
