# Конвертер валют (лабораторная №4)

WPF-приложение на .NET 10, MVVM. Курсы берутся с [cbr-xml-daily.ru](https://www.cbr-xml-daily.ru/)
**через собственный веб-сервер**, который кеширует ответы ЦБ.

## Запуск в Rider

1. Открыть `CurrencyConverter.slnx`.
2. Запустить **CurrencyConverter.Server** (слушает `http://localhost:5080`).
3. Запустить **CurrencyConverter.Wpf**.

Чтобы запускать оба проекта одной кнопкой: *Run → Edit Configurations → + → Compound*, добавить Server и Wpf.
Адрес сервера для клиента задаётся в `src/CurrencyConverter.Wpf/appsettings.json` (`Server:BaseUrl`).

Тесты: `dotnet test CurrencyConverter.slnx` или окно Unit Tests в Rider.

## Структура

| Проект | Что внутри |
|---|---|
| `Shared` | модели `Currency`, `ExchangeRates` (общий контракт клиента и сервера) |
| `Core` | `MainViewModel`, `RatesService` (поиск курса по дням назад), интерфейсы. Без зависимостей от WPF/сети/БД |
| `Infrastructure` | `HttpRatesApi` (клиент нашего сервера), SQLite-хранилища курсов и состояния |
| `Server` | ASP.NET Core minimal API: `GET /api/rates/{yyyy-MM-dd}`, кеш ответов ЦБ в памяти |
| `Wpf` | окно, DI-композиция (`App.xaml.cs`) |
| `Tests` | xUnit + NSubstitute (моки) + FakeTimeProvider |

## Соответствие методичке

- Курсы и названия валют с cbr-xml-daily.ru — `Server/CbrClient.cs`, рубль добавляется вручную (его нет в списке ЦБ).
- Курсы на выбранную дату — `DatePicker`, подпись под ним.
- Пересчёт при смене валюты, даты или вводе в любое поле — `MainViewModel`.
- Нет курса на дату → идём по дням назад (до 30 дней), в подписи пишем, на какую дату нашли — `RatesService`, `MainViewModel.BuildRateInfo`.
- Запоминает курсы, дату, валюты и значения — SQLite (`%LOCALAPPDATA%\CurrencyConverter\app.db`).
- Запросы идут в свой веб-сервер, он кеширует ответы ЦБ — `RatesProxyService`.
- Unit-тесты ViewModel — `tests/.../MainViewModelTests.cs`.
- Сборка и тесты на GitHub — `.github/workflows/ci.yml`.

## Что такое моки

В тесте `MainViewModel` вместо настоящих `IRatesService` и `IAppStateStore` подставляются заглушки
(`Substitute.For<IRatesService>()`) с заранее заданными ответами. Тесты не ходят в сеть и не пишут в БД.

## Docker (сервер)

    docker build -t currency-converter-server .
    docker run -p 5080:8080 currency-converter-server
