using CurrencyConverter.Server;
using CurrencyConverter.Shared;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<CbrOptions>(builder.Configuration.GetSection(CbrOptions.SectionName));
builder.Services.Configure<RatesCacheOptions>(builder.Configuration.GetSection(RatesCacheOptions.SectionName));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddHttpClient<ICbrClient, CbrClient>((serviceProvider, client) =>
{
    var options = serviceProvider.GetRequiredService<IOptions<CbrOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl);
    client.Timeout = options.Timeout;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("CurrencyConverter/1.0");
});

builder.Services.AddScoped<RatesProxyService>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok("healthy"));


app.MapGet("/api/rates/{date}", async Task<Results<Ok<ExchangeRates>, NotFound, ProblemHttpResult>> (
    DateOnly date,
    RatesProxyService service,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    try
    {
        var rates = await service.GetAsync(date, cancellationToken);
        if (rates is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(rates);
    }
    catch (UpstreamUnavailableException ex)
    {
        logger.LogWarning(ex, "Не удалось получить курсы на {Date}", date);
        return TypedResults.Problem(
            title: "Сервис ЦБ недоступен",
            statusCode: StatusCodes.Status502BadGateway);
    }
});

app.Run();
