using System.Globalization;
using CurrencyConverter.Core.Services;

namespace CurrencyConverter.Tests;

public class AmountFormatTests
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("1,5", 1.5)]
    [InlineData("1.5", 1.5)]
    [InlineData("1 000,5", 1000.5)]
    [InlineData(" 0,25 ", 0.25)]
    [InlineData("1,", 1)]
    public void TryParse_ValidInput_ReturnsValue(string text, double expected)
    {
        Assert.True(AmountFormat.TryParse(text, out var value));
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1,2,3")]
    [InlineData(",")]
    public void TryParse_InvalidInput_ReturnsFalse(string? text)
    {
        Assert.False(AmountFormat.TryParse(text, out _));
    }

    [Fact]
    public void Format_UsesCultureSeparator()
    {
        Assert.Equal("46,71", AmountFormat.Format(46.71m, new CultureInfo("ru-RU")));
        Assert.Equal("46.71", AmountFormat.Format(46.71m, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Format_RoundsToFourDecimals_AndTrimsZeros()
    {
        var ru = new CultureInfo("ru-RU");
        Assert.Equal("0,0125", AmountFormat.Format(0.01249m, ru));
        Assert.Equal("1", AmountFormat.Format(1.00000m, ru));
        Assert.Equal("0", AmountFormat.Format(0m, ru));
    }
}
