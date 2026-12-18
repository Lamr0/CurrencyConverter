using System.Text.Json.Serialization;

namespace CurrencyConverter.Core.Models;

/// <summary>Какое из двух полей суммы пользователь менял последним (от него считаем второе).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AmountField
{
    From,
    To
}

/// <summary>Состояние, которое приложение запоминает между запусками.</summary>
public sealed record AppState(
    DateOnly? Date,
    string? FromCode,
    string? ToCode,
    string? FromAmount,
    string? ToAmount,
    AmountField LastEdited = AmountField.From);
