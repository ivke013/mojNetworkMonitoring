using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Vortex.Core;

namespace Vortex.App.ViewModels;

public partial class FlowRowViewModel : ObservableObject
{
    public string Key { get; private set; } = "";
    public int ProcessId { get; private set; }
    public long ProcessStartTicks { get; private set; }
    public DateTime HighlightUntil { get; private set; }
    public ConnectionObservation? Source { get; private set; }

    [ObservableProperty] private ImageSource? _icon;
    [ObservableProperty] private string _processName = "";
    [ObservableProperty] private string _executablePath = "";
    [ObservableProperty] private string _localAddress = "";
    [ObservableProperty] private int _localPort;
    [ObservableProperty] private string _remoteAddress = "";
    [ObservableProperty] private int _remotePort;
    [ObservableProperty] private string _hostname = "—";
    [ObservableProperty] private string _protocol = "";
    [ObservableProperty] private string _portHint = "";
    [ObservableProperty] private string _state = "—";
    [ObservableProperty] private string _direction = "Nepoznato";
    [ObservableProperty] private string _bytesSentText = "—";
    [ObservableProperty] private string _bytesReceivedText = "—";
    [ObservableProperty] private long _bytesSentSort = -1;
    [ObservableProperty] private long _bytesReceivedSort = -1;
    [ObservableProperty] private string _started = "—";
    [ObservableProperty] private string _ended = "—";
    [ObservableProperty] private string _duration = "—";
    [ObservableProperty] private double _durationSort;
    [ObservableProperty] private string _scope = "—";
    [ObservableProperty] private RowHighlight _highlight = RowHighlight.None;

    public static FlowRowViewModel Create(ConnectionObservation flow, DateTime now)
    {
        var row = new FlowRowViewModel();
        row.Apply(flow, now, isNew: !flow.RecentlyClosed);
        return row;
    }

    public void Update(ConnectionObservation flow, DateTime now) => Apply(flow, now, isNew: false);

    private void Apply(ConnectionObservation flow, DateTime now, bool isNew)
    {
        Source = flow;
        Key = flow.Key;
        ProcessId = flow.ProcessId;
        ProcessStartTicks = flow.ProcessStartTicks;
        ProcessName = string.IsNullOrWhiteSpace(flow.ProcessName) ? "—" : flow.ProcessName;
        ExecutablePath = flow.ExecutablePath ?? "";
        LocalAddress = flow.LocalAddress;
        LocalPort = flow.LocalPort;
        RemoteAddress = string.IsNullOrWhiteSpace(flow.RemoteAddress) ? "—" : flow.RemoteAddress;
        RemotePort = flow.RemotePort;
        Hostname = flow.HostnameText;
        Protocol = flow.ProtocolName;
        PortHint = flow.PortHint ?? "";
        State = flow.StateText;
        Direction = flow.DirectionName;
        BytesSentText = QuantityFormat.Bytes(flow.BytesSent, flow.BytesOrigin);
        BytesReceivedText = QuantityFormat.Bytes(flow.BytesReceived, flow.BytesOrigin);
        BytesSentSort = flow.BytesSent ?? -1;
        BytesReceivedSort = flow.BytesReceived ?? -1;
        Started = QuantityFormat.Time(flow.StartedAtUtc, flow.StartOrigin);
        Ended = QuantityFormat.Time(flow.EndedAtUtc, flow.EndOrigin);
        Duration = QuantityFormat.Duration(flow.StartedAtUtc, flow.EndedAtUtc, now);
        DurationSort = flow.StartedAtUtc is null ? 0 : ((flow.EndedAtUtc ?? now) - flow.StartedAtUtc.Value).TotalSeconds;
        Scope = flow.ScopeName;

        if (flow.RecentlyClosed)
            Highlight = RowHighlight.Closed;
        else if (isNew)
        {
            Highlight = RowHighlight.New;
            HighlightUntil = now.AddSeconds(2);
        }
        else if (Highlight == RowHighlight.New && now >= HighlightUntil)
            Highlight = RowHighlight.None;
        else if (Highlight == RowHighlight.Closed)
            Highlight = RowHighlight.None;
    }
}
