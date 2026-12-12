using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Vortex.Core;

namespace Vortex.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IMonitorService _monitor;

    public DashboardViewModel Dashboard { get; }
    public LiveConnectionsViewModel Live { get; }
    public ApplicationsViewModel Applications { get; }
    public DnsMonitorViewModel Dns { get; }
    public HistoryViewModel History { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty] private object _currentPage;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _hideLocal;
    [ObservableProperty] private bool _internetOnly;
    [ObservableProperty] private bool _showListeners;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private string _statusText = "Praćenje je zaustavljeno.";
    [ObservableProperty] private string _pauseButtonText = "Pauziraj prikaz";
    [ObservableProperty] private string _banner = "";
    [ObservableProperty] private string _navKey = "Dashboard";

    public MainViewModel(IMonitorService monitor, IHistoryStore history)
    {
        _monitor = monitor;
        Dashboard = new DashboardViewModel();
        Live = new LiveConnectionsViewModel();
        Applications = new ApplicationsViewModel(history, monitor);
        Dns = new DnsMonitorViewModel();
        History = new HistoryViewModel(history);
        Settings = new SettingsViewModel(history, monitor);
        _currentPage = Dashboard;
        monitor.SnapshotUpdated += (_, snapshot) =>
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => Apply(snapshot));
    }

    partial void OnSearchTextChanged(string value) => PushFilter();
    partial void OnHideLocalChanged(bool value) => PushFilter();
    partial void OnInternetOnlyChanged(bool value) => PushFilter();
    partial void OnShowListenersChanged(bool value) => PushFilter();

    [RelayCommand]
    private void Start()
    {
        _monitor.Start();
        PushFilter();
        _monitor.SetDisplayPaused(IsPaused);
        _monitor.SetReverseDnsEnabled(Settings.ReverseDns);
        _monitor.SetCorrelationWindow(TimeSpan.FromSeconds(Math.Clamp(Settings.CorrelationSeconds, 5, 600)));
    }

    [RelayCommand]
    private void Stop() => _monitor.Stop();

    partial void OnIsPausedChanged(bool value) =>
        PauseButtonText = value ? "Nastavi prikaz" : "Pauziraj prikaz";

    [RelayCommand]
    private void TogglePause()
    {
        IsPaused = !IsPaused;
        _monitor.SetDisplayPaused(IsPaused);
    }

    [RelayCommand]
    private void Clear() => _monitor.ClearDisplay();

    [RelayCommand]
    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV datoteka (*.csv)|*.csv|JSON datoteka (*.json)|*.json",
            Title = "Izvezi",
            FileName = "vortex-network"
        };
        if (dialog.ShowDialog() != true)
            return;

        var json = dialog.FilterIndex == 2;
        if (CurrentPage == History)
            History.Export(dialog.FileName, json, SearchText);
        else
            Live.Export(dialog.FileName, json);
    }

    [RelayCommand]
    private void FollowSelectedProcess()
    {
        var row = Live.Selected;
        if (row is null || row.ProcessStartTicks == 0)
            return;
        _monitor.Follow(new FollowRequest
        {
            Mode = ProcessFollowMode.SingleInstance,
            ProcessId = row.ProcessId,
            ProcessStartTicks = row.ProcessStartTicks,
            ExecutablePath = row.ExecutablePath,
            Label = row.ProcessName + " (" + row.ProcessId + ")"
        });
    }

    [RelayCommand]
    private void FollowAll() => _monitor.Follow(new FollowRequest { Mode = ProcessFollowMode.All });

    [RelayCommand] private void ShowDashboard() => Navigate("Dashboard", Dashboard);
    [RelayCommand] private void ShowLive() => Navigate("Live", Live);
    [RelayCommand] private void ShowApplications() => Navigate("Applications", Applications);
    [RelayCommand] private void ShowDns() => Navigate("Dns", Dns);
    [RelayCommand] private void ShowHistory()
    {
        Navigate("History", History);
        History.SearchCommand.Execute(SearchText);
    }
    [RelayCommand] private void ShowSettings() => Navigate("Settings", Settings);

    private void Navigate(string key, object page)
    {
        NavKey = key;
        CurrentPage = page;
    }

    private void PushFilter()
    {
        _monitor.SetDisplayFilter(new DisplayFilter
        {
            Search = SearchText,
            HideLocal = HideLocal,
            InternetOnly = InternetOnly,
            ShowListeners = ShowListeners
        });
        if (CurrentPage == History)
            History.SearchCommand.Execute(SearchText);
    }

    private void Apply(MonitorSnapshot snapshot)
    {
        var status = snapshot.Status;
        var etw = status.IsEtwActive ? "ETW aktivan" : "ETW isključen";
        var follow = string.IsNullOrWhiteSpace(status.FollowLabel) ? "Svi procesi" : "Prati se " + status.FollowLabel;
        StatusText = (status.IsRunning ? "Praćenje" : "Zaustavljeno")
            + " · " + etw
            + " · Izgubljeni događaji " + status.EventsLost
            + " · Odbijeni događaji " + status.QueueDrops
            + " · " + follow
            + (status.DisplayPaused ? " · Prikaz pauziran" : "");
        Banner = status.EtwError ?? "";
        if (!snapshot.IncludesRows)
            return;

        Dashboard.Apply(snapshot);
        Live.Apply(snapshot.Flows, status.IsRunning);
        Applications.Apply(snapshot.Applications, SearchText);
        Dns.Apply(snapshot.DnsQueries, SearchText, status.IsRunning, status.IsEtwActive);
    }
}
