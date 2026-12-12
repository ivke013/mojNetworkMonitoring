using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Vortex.App.ViewModels;
using Vortex.Core;
using Vortex.Monitoring;
using Vortex.Storage;

namespace Vortex.App;

public partial class App : Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        var culture = CultureInfo.GetCultureInfo("sr-Latn-RS");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        AppPaths.EnsureRoot();
        _host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton<IHistoryStore, SqliteHistoryStore>();
                services.AddSingleton<IMonitorService, NetworkMonitorService>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

        var history = _host.Services.GetRequiredService<IHistoryStore>();
        history.Initialize();
        history.PurgeExpired();
        var monitor = _host.Services.GetRequiredService<IMonitorService>();
        monitor.SetCorrelationWindow(TimeSpan.FromSeconds(history.CorrelationWindowSeconds));
        monitor.SetReverseDnsEnabled(history.ReverseDnsEnabled);
        _host.Services.GetRequiredService<MainWindow>().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            var monitor = _host.Services.GetService<IMonitorService>();
            monitor?.Stop();
            monitor?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
            _host.Services.GetService<IHistoryStore>()?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            AppPaths.EnsureRoot();
            File.AppendAllText(AppPaths.LogPath, DateTime.Now.ToString("o") + " " + e.Exception + Environment.NewLine);
        }
        catch (IOException)
        {
        }
    }
}
