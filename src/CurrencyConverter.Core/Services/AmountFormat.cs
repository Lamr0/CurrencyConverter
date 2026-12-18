using System.Globalization;

namespace CurrencyConverter.Core.Services;

/// <summary>Разбор и форматирование введённых сумм.</summary>
public static class AmountFormat
{
    /// <summary>
    /// Принимает и запятую, и точку как разделитель, игнорирует пробелы ("1 000,5").
    /// Отрицательные числа не допускаются.
    /// </summary>
    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>До 4 знаков после запятой, без лишних нулей, в формате заданной культуры.</summary>
    public static string Format(decimal value, IFormatProvider culture) =>
        Math.Round(value, 4, MidpointRounding.AwayFromZero).ToString("0.####", culture);
}
