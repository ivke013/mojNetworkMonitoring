using Vortex.Core;

namespace Vortex.Monitoring;

internal enum PacketKind
{
    Connect,
    Accept,
    Send,
    Receive,
    Disconnect
}

internal abstract record CaptureItem;

internal sealed record PollItem(DateTime Utc, List<TableEndpoint> Rows, List<IpNetwork> Subnets) : CaptureItem;

internal sealed record TransportItem(
    DateTime Utc,
    PacketKind Kind,
    TransportProtocol Protocol,
    int ProcessId,
    string LocalAddress,
    int LocalPort,
    string RemoteAddress,
    int RemotePort,
    int Size) : CaptureItem;

internal sealed record DnsItem(
    DateTime Utc,
    int EventId,
    int ProcessId,
    string QueryName,
    int QueryType,
    int? StatusCode,
    IReadOnlyList<string> Addresses) : CaptureItem;

internal sealed record ProcessLifeItem(DateTime Utc, bool Started, int ProcessId, string? Name, string? Path) : CaptureItem;

internal sealed record LossItem(long TotalLost) : CaptureItem;

internal sealed record AdapterItem(DateTime Utc, long Sent, long Received) : CaptureItem;

internal sealed record PtrItem(string Address, string? Hostname) : CaptureItem;

internal sealed record FollowItem(FollowRequest Request) : CaptureItem;

internal sealed record EtwStatusItem(bool Active, string? Error) : CaptureItem;

internal sealed record ClearItem : CaptureItem;

internal sealed record StopFlushItem(DateTime Utc) : CaptureItem;

internal sealed record PublishItem : CaptureItem;
