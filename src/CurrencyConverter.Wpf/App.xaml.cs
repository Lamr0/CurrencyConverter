using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using CurrencyConverter.Core.Abstractions;
using CurrencyConverter.Core.Services;
using CurrencyConverter.Core.ViewModels;
using CurrencyConverter.Infrastructure.Http;
using CurrencyConverter.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net.Http;
namespace CurrencyConverter.Wpf;

public partial class App : Application
{
    private IHost? _host;

    static App()
    {
        // По умолчанию WPF форматирует даты в en-US независимо от настроек Windows.
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            _host?.Services.GetService<ILogger<App>>()?.LogError(args.Exception, "Необработанная ошибка UI");
            MessageBox.Show(args.Exception.Message, "Конвертер валют", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        try
        {
            _host = BuildHost(e.Args);
            _host.Services.GetRequiredService<MainWindow>().Show();
            await _host.Services.GetRequiredService<MainViewModel>().InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось запустить приложение:\n{ex.Message}", "Конвертер валют",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try
            {
                var viewModel = _host.Services.GetRequiredService<MainViewModel>();
                // Task.Run, чтобы не заблокировать UI-поток, ожидая продолжение на нём же.
                Task.Run(() => viewModel.FlushStateAsync()).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _host.Services.GetService<ILogger<App>>()?.LogError(ex, "Не удалось сохранить состояние при выходе");
            }

            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static IHost BuildHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory
        });

        var serverUrl = builder.Configuration["Server:BaseUrl"]
            ?? throw new InvalidOperationException("В appsettings.json не задан Server:BaseUrl.");

        var databasePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CurrencyConverter",
            "app.db");

        var services = builder.Services;

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(CultureInfo.CurrentCulture);

        services.AddSingleton(new SqliteDatabase(databasePath));
        services.AddSingleton<IRatesCache, SqliteRatesCache>();
        services.AddSingleton<IAppStateStore, SqliteAppStateStore>();

        services.AddHttpClient<IRatesApi, HttpRatesApi>(client =>
            {
                client.BaseAddress = new Uri(serverUrl.TrimEnd('/') + "/", UriKind.Absolute);
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            });

        services.AddSingleton<IRatesService, RatesService>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        return builder.Build();
    }
}
