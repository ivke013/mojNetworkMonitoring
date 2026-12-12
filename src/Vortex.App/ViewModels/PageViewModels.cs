using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vortex.App.Services;
using Vortex.Core;
using Vortex.Storage;

namespace Vortex.App.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    public ObservableCollection<double> SendValues { get; } = new();
    public ObservableCollection<double> ReceiveValues { get; } = new();
    public ObservableCollection<ApplicationObservation> TopApplications { get; } = new();

    [ObservableProperty] private string _upload = "—";
    [ObservableProperty] private string _download = "—";
    [ObservableProperty] private string _sendRate = "—";
    [ObservableProperty] private string _receiveRate = "—";
    [ObservableProperty] private int _activeConnections;
    [ObservableProperty] private int _activeProcesses;
    [ObservableProperty] private string _topNote = "Bajte po aplikaciji vidiš kada ETW snimanje počne.";

    public void Apply(MonitorSnapshot snapshot)
    {
        var status = snapshot.Status;
        Upload = QuantityFormat.Bytes(status.AdapterBytesSent);
        Download = QuantityFormat.Bytes(status.AdapterBytesReceived);
        SendRate = QuantityFormat.Rate(status.SendBytesPerSecond);
        ReceiveRate = QuantityFormat.Rate(status.ReceiveBytesPerSecond);
        ActiveConnections = status.ActiveConnections;
        ActiveProcesses = status.ActiveProcesses;
        Replace(SendValues, status.SendRateHistory);
        Replace(ReceiveValues, status.ReceiveRateHistory);
        TopApplications.Clear();
        foreach (var app in snapshot.TopApplications)
            TopApplications.Add(app);
        TopNote = status.IsEtwActive
            ? "Redosled je po bajtovima od početka praćenja. Zbir adaptera je drugo merenje."
            : "Bajte po aplikaciji ostaju prazne dok ETW snimanje nije aktivno. Grafikon koristi brojače adaptera.";
    }

    private static void Replace(ObservableCollection<double> target, IReadOnlyList<double> values)
    {
        target.Clear();
        foreach (var value in values)
            target.Add(value);
    }
}

public partial class LiveConnectionsViewModel : ObservableObject
{
    private readonly Dictionary<string, FlowRowViewModel> _index = new();

    public ObservableCollection<FlowRowViewModel> Rows { get; } = new();

    [ObservableProperty] private FlowRowViewModel? _selected;
    [ObservableProperty] private string _emptyMessage = "Pokreni praćenje da vidiš veze.";

    public void Apply(IReadOnlyList<ConnectionObservation> flows, bool running)
    {
        var now = DateTime.UtcNow;
        var seen = new HashSet<string>();
        foreach (var flow in flows)
        {
            seen.Add(flow.Key);
            if (_index.TryGetValue(flow.Key, out var row))
                row.Update(flow, now);
            else
            {
                row = FlowRowViewModel.Create(flow, now);
                _index[flow.Key] = row;
                Rows.Add(row);
                IconCache.Queue(row);
            }
        }

        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (seen.Contains(Rows[i].Key))
                continue;
            _index.Remove(Rows[i].Key);
            Rows.RemoveAt(i);
        }

        EmptyMessage = Rows.Count == 0
            ? running ? "Nijedna veza ne odgovara trenutnom filteru." : "Pokreni praćenje da vidiš veze."
            : "";
    }

    public void Export(string path, bool json)
    {
        var flows = Rows.Select(row => row.Source).Where(flow => flow is not null).Cast<ConnectionObservation>();
        Write(path, json, flows);
    }

    public static void Write(string path, bool json, IEnumerable<ConnectionObservation> flows)
    {
        if (json)
        {
            using var stream = File.Create(path);
            FlowExport.WriteJson(stream, flows);
            return;
        }

        using var writer = new StreamWriter(path);
        FlowExport.WriteCsv(writer, flows);
    }
}

public partial class ApplicationsViewModel : ObservableObject
{
    private readonly IHistoryStore _history;
    private readonly IMonitorService _monitor;
    private IReadOnlyList<ApplicationObservation> _all = Array.Empty<ApplicationObservation>();
    private string _search = "";
    private bool _restoring;

    public ObservableCollection<ApplicationObservation> Applications { get; } = new();
    public ObservableCollection<ConnectionObservation> History { get; } = new();

    [ObservableProperty] private ApplicationObservation? _selected;

    public ApplicationsViewModel(IHistoryStore history, IMonitorService monitor)
    {
        _history = history;
        _monitor = monitor;
    }

    public void Apply(IReadOnlyList<ApplicationObservation> applications, string search)
    {
        _all = applications;
        _search = search;
        Refresh();
    }

    partial void OnSelectedChanged(ApplicationObservation? value)
    {
        if (!_restoring)
            LoadHistory(value);
    }

    private void LoadHistory(ApplicationObservation? value)
    {
        History.Clear();
        if (string.IsNullOrWhiteSpace(value?.ExecutablePath))
            return;

        var path = value.ExecutablePath;
        var key = value.GroupKey;
        _ = Task.Run(() =>
        {
            var rows = _history.SearchFlows(new HistoryQuery { ExecutablePath = path, Limit = 300 });
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (!string.Equals(Selected?.GroupKey, key, StringComparison.Ordinal))
                    return;
                History.Clear();
                foreach (var row in rows)
                    History.Add(row);
            });
        });
    }

    [RelayCommand]
    private void FollowExecutable()
    {
        if (string.IsNullOrWhiteSpace(Selected?.ExecutablePath))
            return;
        _monitor.Follow(new FollowRequest
        {
            Mode = ProcessFollowMode.SameExecutable,
            ExecutablePath = Selected.ExecutablePath,
            Label = Selected.Name
        });
    }

    private void Refresh()
    {
        var selectedKey = Selected?.GroupKey;
        _restoring = true;
        Applications.Clear();
        foreach (var app in _all.Where(Matches))
            Applications.Add(app);
        Selected = Applications.FirstOrDefault(app => app.GroupKey == selectedKey)
            ?? (selectedKey is null ? Applications.FirstOrDefault() : null);
        _restoring = false;
        if (Selected?.GroupKey != selectedKey)
            LoadHistory(Selected);
    }

    private bool Matches(ApplicationObservation app)
    {
        if (string.IsNullOrWhiteSpace(_search))
            return true;
        return app.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || (app.ExecutablePath?.Contains(_search, StringComparison.OrdinalIgnoreCase) ?? false)
            || app.Domains.Any(domain => domain.Name.Contains(_search, StringComparison.OrdinalIgnoreCase))
            || app.RemoteAddresses.Any(address => address.Contains(_search, StringComparison.OrdinalIgnoreCase));
    }
}

public partial class DnsMonitorViewModel : ObservableObject
{
    private IReadOnlyList<DnsObservation> _all = Array.Empty<DnsObservation>();
    private string _search = "";

    public ObservableCollection<DnsObservation> Queries { get; } = new();

    [ObservableProperty] private string _emptyMessage = "DNS upiti se pojavljuju kada ETW snimanje radi.";

    public void Apply(IReadOnlyList<DnsObservation> queries, string search, bool running, bool etw)
    {
        _all = queries;
        _search = search;
        var filtered = _all.Where(Matches).ToList();
        if (filtered.Count >= Queries.Count)
        {
            var prefix = true;
            for (var i = 0; i < Queries.Count; i++)
            {
                if (!SameQuery(Queries[i], filtered[i]))
                {
                    prefix = false;
                    break;
                }
            }

            if (prefix)
            {
                for (var i = Queries.Count; i < filtered.Count; i++)
                    Queries.Add(filtered[i]);
                SetEmpty(running, etw);
                return;
            }
        }

        Queries.Clear();
        foreach (var query in filtered)
            Queries.Add(query);
        SetEmpty(running, etw);
    }

    private void SetEmpty(bool running, bool etw)
    {
        EmptyMessage = Queries.Count == 0
            ? !running
                ? "DNS upiti se pojavljuju kada praćenje radi."
                : !etw
                    ? "ETW nije aktivan, pa Windows DNS događaji nisu dostupni."
                    : "Nijedan DNS upit ne odgovara filteru. Upiti koji zaobilaze Windows rezolver se ne prikazuju."
            : "";
    }

    private static bool SameQuery(DnsObservation left, DnsObservation right) =>
        left.ObservedAtUtc == right.ObservedAtUtc
        && left.ProcessId == right.ProcessId
        && string.Equals(left.QueryName, right.QueryName, StringComparison.OrdinalIgnoreCase)
        && left.Completed == right.Completed
        && left.StatusCode == right.StatusCode;

    private bool Matches(DnsObservation query)
    {
        if (string.IsNullOrWhiteSpace(_search))
            return true;
        return query.QueryName.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || (query.ProcessName?.Contains(_search, StringComparison.OrdinalIgnoreCase) ?? false)
            || query.Addresses.Any(address => address.Contains(_search, StringComparison.OrdinalIgnoreCase));
    }
}

public partial class HistoryViewModel : ObservableObject
{
    private readonly IHistoryStore _history;

    public ObservableCollection<ConnectionObservation> Rows { get; } = new();

    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private string _summary = "Zatvorene veze čuvaju se na ovom računaru.";

    public HistoryViewModel(IHistoryStore history)
    {
        _history = history;
        FromDate = DateTime.Today.AddDays(-7);
        ToDate = DateTime.Today;
    }

    [RelayCommand]
    private void Search(string? text)
    {
        var query = BuildQuery(text);
        var rows = _history.SearchFlows(query);
        Rows.Clear();
        foreach (var row in rows)
            Rows.Add(row);
        Summary = ClosedCountText(rows.Count);
    }

    public void Export(string path, bool json, string? text) =>
        _history.ExportFlows(path, BuildQuery(text), json);

    private static string ClosedCountText(int count)
    {
        var mod100 = count % 100;
        var mod10 = count % 10;
        if (mod100 is >= 11 and <= 14)
            return $"{count} zatvorenih veza.";
        return mod10 switch
        {
            1 => $"{count} zatvorena veza.",
            2 or 3 or 4 => $"{count} zatvorene veze.",
            _ => $"{count} zatvorenih veza."
        };
    }

    private HistoryQuery BuildQuery(string? text)
    {
        DateTime? from = FromDate?.Date.ToUniversalTime();
        DateTime? to = ToDate?.Date.AddDays(1).AddTicks(-1).ToUniversalTime();
        return new HistoryQuery
        {
            Text = string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
            FromUtc = from,
            ToUtc = to,
            Limit = 2000
        };
    }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly IHistoryStore _history;
    private readonly IMonitorService _monitor;

    [ObservableProperty] private int _retentionDays = 30;
    [ObservableProperty] private bool _keepForever;
    [ObservableProperty] private int _correlationSeconds = 120;
    [ObservableProperty] private bool _reverseDns = true;
    [ObservableProperty] private string _savedMessage = "";

    public SettingsViewModel(IHistoryStore history, IMonitorService monitor)
    {
        _history = history;
        _monitor = monitor;
        RetentionDays = history.RetentionDays <= 0 ? 30 : history.RetentionDays;
        KeepForever = history.RetentionDays <= 0;
        CorrelationSeconds = history.CorrelationWindowSeconds;
        ReverseDns = history.ReverseDnsEnabled;
    }

    [RelayCommand]
    private void Save()
    {
        var days = KeepForever ? 0 : Math.Clamp(RetentionDays, 1, 365);
        var window = Math.Clamp(CorrelationSeconds, 5, 600);
        _history.SaveSettings(days, window, ReverseDns);
        _monitor.SetCorrelationWindow(TimeSpan.FromSeconds(window));
        _monitor.SetReverseDnsEnabled(ReverseDns);
        SavedMessage = "Podešavanja su sačuvana na ovom računaru.";
    }

    [RelayCommand]
    private void ClearHistory()
    {
        _history.ClearAll();
        SavedMessage = "Baza istorije je obrisana. Aktivni prikaz nije menjan.";
    }
}
