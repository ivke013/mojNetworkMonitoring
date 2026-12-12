namespace Vortex.Core;

public enum DataOrigin
{
    Observed,
    FirstSeen,
    Inferred,
    Approximate,
    Unavailable
}

public enum TransportProtocol
{
    Tcp,
    Udp
}

public enum NetworkScope
{
    Unknown,
    Loopback,
    Lan,
    Internet
}

public enum FlowDirection
{
    Unknown,
    Outbound,
    Inbound
}

public enum CorrelationConfidence
{
    None,
    Low,
    Ambiguous,
    High
}

public enum FlowEndReason
{
    None,
    Disconnect,
    Disappeared,
    MonitoringStopped
}

public enum PublisherStatus
{
    Unavailable,
    Unsigned,
    Signed
}

public enum HostnameSource
{
    None,
    ForwardDns,
    ReverseDns
}

public enum ProcessFollowMode
{
    All,
    SingleInstance,
    SameExecutable
}

public enum RowHighlight
{
    None,
    New,
    Closed
}
