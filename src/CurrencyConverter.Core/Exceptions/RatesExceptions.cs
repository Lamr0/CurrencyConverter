namespace CurrencyConverter.Core.Exceptions;

/// <summary>Базовое исключение получения курсов. Сообщение предназначено для показа пользователю.</summary>
public abstract class RatesException : Exception
{
    protected RatesException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>Курсы не найдены ни на выбранную дату, ни в пределах глубины поиска назад.</summary>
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

/// <summary>Сервер курсов недоступен или ответил ошибкой.</summary>
public sealed class RatesUnavailableException : RatesException
{
    public RatesUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
