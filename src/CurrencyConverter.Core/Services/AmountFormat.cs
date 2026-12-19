using System.Globalization;

namespace CurrencyConverter.Core.Services;

public static class AmountFormat
{
    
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
    
    public static string Format(decimal value, IFormatProvider culture) =>
        Math.Round(value, 4, MidpointRounding.AwayFromZero).ToString("0.####", culture);
}
