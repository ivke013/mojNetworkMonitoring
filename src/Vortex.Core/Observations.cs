namespace Vortex.Core;

public sealed class ConnectionObservation
{
    public required string Key { get; init; }
    public TransportProtocol Transport { get; init; }
    public int ProcessId { get; init; }
    public long ProcessStartTicks { get; init; }
    public string ProcessName { get; init; } = "";
    public string? ExecutablePath { get; init; }
    public string? FileVersion { get; init; }
    public string? Publisher { get; init; }
    public PublisherStatus PublisherStatus { get; init; }
    public string LocalAddress { get; init; } = "";
    public int LocalPort { get; init; }
    public string RemoteAddress { get; init; } = "";
    public int RemotePort { get; init; }
    public string? Hostname { get; init; }
    public HostnameSource HostnameSource { get; init; }
    public string? PortHint { get; init; }
    public string? TcpState { get; init; }
    public FlowDirection Direction { get; init; }
    public DataOrigin DirectionOrigin { get; init; }
    public long? BytesSent { get; init; }
    public long? BytesReceived { get; init; }
    public DataOrigin BytesOrigin { get; init; }
    public DateTime? StartedAtUtc { get; init; }
    public DataOrigin StartOrigin { get; init; }
    public DateTime? EndedAtUtc { get; init; }
    public DataOrigin EndOrigin { get; init; }
    public FlowEndReason EndReason { get; init; }
    public NetworkScope Scope { get; init; }
    public bool IsListener { get; init; }
    public bool RecentlyClosed { get; init; }
    public CorrelationConfidence DomainConfidence { get; init; }
    public IReadOnlyList<string> Domains { get; init; } = Array.Empty<string>();

    public string ProtocolName => Transport == TransportProtocol.Tcp ? "TCP" : "UDP";

    public string DirectionName
    {
        get
        {
            if (Direction == FlowDirection.Unknown || DirectionOrigin == DataOrigin.Unavailable)
                return "Nepoznato";

            var name = Direction == FlowDirection.Inbound ? "Dolazni" : "Odlazni";
            return DirectionOrigin == DataOrigin.Inferred ? name + " (pretpostavka)" : name;
        }
    }

    public string ScopeName => Scope switch
    {
        NetworkScope.Loopback => "Lokalna petlja",
        NetworkScope.Lan => "Lokalna mreža",
        NetworkScope.Internet => "Internet",
        _ => "—"
    };

    public string HostnameText => HostnameSource switch
    {
        HostnameSource.ForwardDns when !string.IsNullOrWhiteSpace(Hostname) => Hostname!,
        HostnameSource.ReverseDns when !string.IsNullOrWhiteSpace(Hostname) => Hostname + " (PTR)",
        HostnameSource.None when DomainConfidence == CorrelationConfidence.Ambiguous => "više domena",
        _ => "—"
    };

    public string StateText => TcpState switch
    {
        null or "" => "—",
        "Closed" => "Zatvoreno",
        "Listen" => "Sluša",
        "SynSent" => "SYN poslat",
        "SynReceived" => "SYN primljen",
        "Established" => "Uspostavljeno",
        "FinWait1" => "Čeka FIN 1",
        "FinWait2" => "Čeka FIN 2",
        "CloseWait" => "Čeka zatvaranje",
        "Closing" => "Zatvara se",
        "LastAck" => "Poslednji ACK",
        "TimeWait" => "Čeka vreme",
        "DeleteTcb" => "Brisanje",
        _ => TcpState
    };

    public string EndReasonText => EndReason switch
    {
        FlowEndReason.Disconnect => "Prekid",
        FlowEndReason.Disappeared => "Nestalo",
        FlowEndReason.MonitoringStopped => "Praćenje zaustavljeno",
        _ => "—"
    };

    public string BytesOriginText => DescribeOrigin(BytesOrigin);

    public string DomainsText => Domains.Count == 0 ? "—" : string.Join("; ", Domains);

    public string EndedText => EndedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "—";

    public string PublisherText => PublisherStatus switch
    {
        PublisherStatus.Signed when !string.IsNullOrWhiteSpace(Publisher) => Publisher!,
        PublisherStatus.Unsigned => "Nije potpisano",
        _ => "Nedostupno"
    };

    public static string DescribeOrigin(DataOrigin origin) => origin switch
    {
        DataOrigin.Observed => "Posmatrano",
        DataOrigin.FirstSeen => "Prvi put viđeno",
        DataOrigin.Inferred => "Pretpostavka",
        DataOrigin.Approximate => "Približno",
        _ => "Nedostupno"
    };
}

public sealed class DnsObservation
{
    public DateTime ObservedAtUtc { get; init; }
    public int? ProcessId { get; init; }
    public long ProcessStartTicks { get; init; }
    public string? ProcessName { get; init; }
    public string QueryName { get; init; } = "";
    public int QueryType { get; init; }
    public string QueryTypeName { get; init; } = "";
    public int? StatusCode { get; init; }
    public string StatusName { get; init; } = "";
    public IReadOnlyList<string> Addresses { get; init; } = Array.Empty<string>();
    public bool Completed { get; init; }
    public DataOrigin ProcessOrigin { get; init; }

    public string AddressText => Addresses.Count == 0 ? "—" : string.Join("; ", Addresses);

    public string TimeText => ObservedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    public string ProcessText => string.IsNullOrWhiteSpace(ProcessName) ? "—" : ProcessName;

    public string PidText => ProcessOrigin == DataOrigin.Unavailable || ProcessId is null ? "—" : ProcessId.Value.ToString();
}

public sealed class DomainAttribution
{
    public required string Name { get; init; }
    public CorrelationConfidence Confidence { get; init; }

    public string Label => Confidence switch
    {
        CorrelationConfidence.High => Name,
        CorrelationConfidence.Ambiguous => Name + " (nejasno)",
        CorrelationConfidence.Low => Name + " (niska pouzdanost)",
        _ => Name
    };
}

public sealed class ApplicationObservation
{
    public required string GroupKey { get; init; }
    public string Name { get; init; } = "";
    public string? ExecutablePath { get; init; }
    public string? FileVersion { get; init; }
    public string? Publisher { get; init; }
    public PublisherStatus PublisherStatus { get; init; }
    public long? BytesSent { get; init; }
    public long? BytesReceived { get; init; }
    public DataOrigin BytesOrigin { get; init; }
    public int ActiveFlows { get; init; }
    public IReadOnlyList<string> RemoteAddresses { get; init; } = Array.Empty<string>();
    public IReadOnlyList<DomainAttribution> Domains { get; init; } = Array.Empty<DomainAttribution>();

    public string PublisherText => PublisherStatus switch
    {
        PublisherStatus.Signed when !string.IsNullOrWhiteSpace(Publisher) => Publisher!,
        PublisherStatus.Unsigned => "Nije potpisano",
        _ => "Nedostupno"
    };

    public string BytesOriginText => ConnectionObservation.DescribeOrigin(BytesOrigin);

    public string VersionText => string.IsNullOrWhiteSpace(FileVersion) ? "—" : FileVersion!;

    public string UploadText => QuantityFormat.Bytes(BytesSent, BytesOrigin);

    public string DownloadText => QuantityFormat.Bytes(BytesReceived, BytesOrigin);

    public string PathText => string.IsNullOrWhiteSpace(ExecutablePath) ? "—" : ExecutablePath!;
}

public sealed class MonitorStatus
{
    public bool IsRunning { get; init; }
    public bool IsEtwActive { get; init; }
    public string? EtwError { get; init; }
    public long EventsLost { get; init; }
    public long QueueDrops { get; init; }
    public bool DisplayPaused { get; init; }
    public bool IsElevated { get; init; }
    public DateTime? StartedAtUtc { get; init; }
    public ProcessFollowMode FollowMode { get; init; }
    public string? FollowLabel { get; init; }
    public long AdapterBytesSent { get; init; }
    public long AdapterBytesReceived { get; init; }
    public double? SendBytesPerSecond { get; init; }
    public double? ReceiveBytesPerSecond { get; init; }
    public int ActiveConnections { get; init; }
    public int ActiveProcesses { get; init; }
    public IReadOnlyList<double> SendRateHistory { get; init; } = Array.Empty<double>();
    public IReadOnlyList<double> ReceiveRateHistory { get; init; } = Array.Empty<double>();
    public bool ReverseDnsEnabled { get; init; }
}

public sealed class MonitorSnapshot
{
    public required MonitorStatus Status { get; init; }
    public required IReadOnlyList<ConnectionObservation> Flows { get; init; }
    public required IReadOnlyList<DnsObservation> DnsQueries { get; init; }
    public required IReadOnlyList<ApplicationObservation> Applications { get; init; }
    public required IReadOnlyList<ApplicationObservation> TopApplications { get; init; }
    public bool IncludesRows { get; init; } = true;

    public static MonitorSnapshot Empty { get; } = new()
    {
        Status = new MonitorStatus(),
        Flows = Array.Empty<ConnectionObservation>(),
        DnsQueries = Array.Empty<DnsObservation>(),
        Applications = Array.Empty<ApplicationObservation>(),
        TopApplications = Array.Empty<ApplicationObservation>(),
        IncludesRows = false
    };
}

public sealed class DisplayFilter
{
    public string Search { get; init; } = "";
    public bool HideLocal { get; init; }
    public bool InternetOnly { get; init; }
    public bool ShowListeners { get; init; }

    public bool Matches(ConnectionObservation flow)
    {
        if (flow.IsListener && !ShowListeners)
            return false;

        if (InternetOnly && flow.Scope != NetworkScope.Internet)
            return false;

        if (HideLocal && flow.Scope is NetworkScope.Loopback or NetworkScope.Lan)
            return false;

        if (string.IsNullOrWhiteSpace(Search))
            return true;

        var term = Search.Trim();
        return Contains(flow.ProcessName, term)
            || Contains(flow.ExecutablePath, term)
            || Contains(flow.LocalAddress, term)
            || Contains(flow.RemoteAddress, term)
            || Contains(flow.Hostname, term)
            || Contains(flow.LocalPort.ToString(), term)
            || Contains(flow.RemotePort.ToString(), term)
            || flow.Domains.Any(domain => Contains(domain, term));
    }

    private static bool Contains(string? value, string term) =>
        !string.IsNullOrEmpty(value) && value.Contains(term, StringComparison.OrdinalIgnoreCase);
}

public sealed record HistoryQuery
{
    public string? Text { get; init; }
    public string? ExecutablePath { get; init; }
    public DateTime? FromUtc { get; init; }
    public DateTime? ToUtc { get; init; }
    public int Limit { get; init; } = 5000;
}

public sealed class FollowRequest
{
    public ProcessFollowMode Mode { get; init; } = ProcessFollowMode.All;
    public int ProcessId { get; init; }
    public long ProcessStartTicks { get; init; }
    public string? ExecutablePath { get; init; }
    public string? Label { get; init; }
}
