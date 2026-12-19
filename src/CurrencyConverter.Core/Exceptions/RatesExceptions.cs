namespace CurrencyConverter.Core.Exceptions;

public abstract class RatesException : Exception
{
    protected RatesException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}


public sealed class RatesNotFoundException : RatesException
{
    public RatesNotFoundException(DateOnly requestedDate, int lookbackDays)
        : base($"Курсы не найдены: на выбранную дату и за предыдущие {lookbackDays} дн. данных нет.")
    {
        RequestedDate = requestedDate;
        LookbackDays = lookbackDays;
    }

    public DateOnly RequestedDate { get; }

    public int LookbackDays { get; }
}

public sealed class RatesUnavailableException : RatesException
{
    public RatesUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
