using System.Text.Json.Serialization;

namespace CurrencyConverter.Core.Models;


[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AmountField
{
    From,
    To
}

public sealed record AppState(
    DateOnly? Date,
    string? FromCode,
    string? ToCode,
    string? FromAmount,
    string? ToAmount,
    AmountField LastEdited = AmountField.From);
