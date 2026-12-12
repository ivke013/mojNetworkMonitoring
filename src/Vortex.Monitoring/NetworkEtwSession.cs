using System.Net;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using Microsoft.Diagnostics.Tracing.Session;
using Vortex.Core;

namespace Vortex.Monitoring;

internal sealed class NetworkEtwSession
{
    public const string SessionName = "VORTEX-NetworkMonitor-Lite";

    private readonly Action<CaptureItem> _enqueue;
    private readonly Func<HashSet<string>> _localAddresses;
    private TraceEventSession? _session;
    private readonly object _sessionGate = new();

    public NetworkEtwSession(Action<CaptureItem> enqueue, Func<HashSet<string>> localAddresses)
    {
        _enqueue = enqueue;
        _localAddresses = localAddresses;
    }

    public int ReadEventsLost()
    {
        lock (_sessionGate)
        {
            try
            {
                return _session?.EventsLost ?? 0;
            }
            catch (ObjectDisposedException)
            {
                return 0;
            }
        }
    }

    public void Stop()
    {
        lock (_sessionGate)
        {
            try
            {
                _session?.Stop();
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }
        }
    }

    public void Run()
    {
        TraceEventSession? session = null;
        try
        {
            session = new TraceEventSession(SessionName) { StopOnDispose = true };
            session.BufferSizeMB = 64;
            lock (_sessionGate)
                _session = session;

            session.EnableKernelProvider(
                KernelTraceEventParser.Keywords.NetworkTCPIP | KernelTraceEventParser.Keywords.Process);
            string? dnsError = null;
            try
            {
                session.EnableProvider("Microsoft-Windows-DNS-Client", TraceEventLevel.Informational);
            }
            catch (Exception ex)
            {
                dnsError = "DNS izvor nije dostupan: " + ex.Message;
            }

            Subscribe(session);
            _enqueue(new EtwStatusItem(true, dnsError));
            session.Source.Process();
            _enqueue(new EtwStatusItem(false, null));
        }
        catch (UnauthorizedAccessException)
        {
            _enqueue(new EtwStatusItem(false, "Za ETW snimanje mreže i DNS-a potrebna su administratorska prava."));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _enqueue(new EtwStatusItem(false, ex.Message));
        }
        finally
        {
            lock (_sessionGate)
            {
                if (ReferenceEquals(_session, session))
                    _session = null;
            }

            session?.Dispose();
        }
    }

    private void Subscribe(TraceEventSession session)
    {
        var kernel = session.Source.Kernel;
        kernel.TcpIpConnect += data => OnPacket(data, PacketKind.Connect, TransportProtocol.Tcp);
        kernel.TcpIpAccept += data => OnPacket(data, PacketKind.Accept, TransportProtocol.Tcp);
        kernel.TcpIpDisconnect += data => OnPacket(data, PacketKind.Disconnect, TransportProtocol.Tcp);
        kernel.TcpIpSend += data => OnPacket(data, PacketKind.Send, TransportProtocol.Tcp);
        kernel.TcpIpRecv += data => OnPacket(data, PacketKind.Receive, TransportProtocol.Tcp);
        kernel.TcpIpConnectIPV6 += data => OnPacket(data, PacketKind.Connect, TransportProtocol.Tcp);
        kernel.TcpIpAcceptIPV6 += data => OnPacket(data, PacketKind.Accept, TransportProtocol.Tcp);
        kernel.TcpIpDisconnectIPV6 += data => OnPacket(data, PacketKind.Disconnect, TransportProtocol.Tcp);
        kernel.TcpIpSendIPV6 += data => OnPacket(data, PacketKind.Send, TransportProtocol.Tcp);
        kernel.TcpIpRecvIPV6 += data => OnPacket(data, PacketKind.Receive, TransportProtocol.Tcp);
        kernel.UdpIpSend += data => OnPacket(data, PacketKind.Send, TransportProtocol.Udp);
        kernel.UdpIpRecv += data => OnPacket(data, PacketKind.Receive, TransportProtocol.Udp);
        kernel.UdpIpSendIPV6 += data => OnPacket(data, PacketKind.Send, TransportProtocol.Udp);
        kernel.UdpIpRecvIPV6 += data => OnPacket(data, PacketKind.Receive, TransportProtocol.Udp);
        kernel.ProcessStart += data => OnProcess(data, started: true);
        kernel.ProcessStop += data => OnProcess(data, started: false);
        session.Source.Dynamic.All += OnDynamic;
    }

    private int _unreadableEvents;

    private void OnPacket(dynamic data, PacketKind kind, TransportProtocol protocol)
    {
        try
        {
            PublishTransport(
                kind,
                protocol,
                (int)data.ProcessID,
                (DateTime)data.TimeStamp,
                (int)data.size,
                (IPAddress)data.saddr,
                (int)data.sport,
                (IPAddress)data.daddr,
                (int)data.dport);
        }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException ex)
        {
            if (Interlocked.Increment(ref _unreadableEvents) == 1)
                _enqueue(new EtwStatusItem(true, "Mrežni događaj nije mogao da se pročita: " + ex.Message));
        }
    }

    private void PublishTransport(
        PacketKind kind,
        TransportProtocol protocol,
        int processId,
        DateTime timestamp,
        int size,
        IPAddress source,
        int sourcePort,
        IPAddress destination,
        int destinationPort)
    {
        var sourceText = IpFormatting.Normalize(source);
        var destinationText = IpFormatting.Normalize(destination);
        var oriented = Orient(kind, sourceText, sourcePort, destinationText, destinationPort);
        _enqueue(new TransportItem(
            timestamp.ToUniversalTime(),
            kind,
            protocol,
            processId,
            oriented.Local,
            oriented.LocalPort,
            oriented.Remote,
            oriented.RemotePort,
            Math.Max(0, size)));
    }

    private (string Local, int LocalPort, string Remote, int RemotePort) Orient(
        PacketKind kind,
        string source,
        int sourcePort,
        string destination,
        int destinationPort)
    {
        var local = _localAddresses();
        var sourceIsLocal = local.Contains(source) || IpFormatting.IsUnspecified(source);
        var destinationIsLocal = local.Contains(destination) || IpFormatting.IsUnspecified(destination);
        if (sourceIsLocal && !destinationIsLocal)
            return (source, sourcePort, destination, destinationPort);
        if (destinationIsLocal && !sourceIsLocal)
            return (destination, destinationPort, source, sourcePort);

        return kind is PacketKind.Connect or PacketKind.Send
            ? (source, sourcePort, destination, destinationPort)
            : (destination, destinationPort, source, sourcePort);
    }

    private void OnProcess(ProcessTraceData data, bool started)
    {
        _enqueue(new ProcessLifeItem(
            data.TimeStamp.ToUniversalTime(),
            started,
            data.ProcessID,
            data.ProcessName,
            data.ImageFileName));
    }

    private void OnDynamic(TraceEvent data)
    {
        if (!string.Equals(data.ProviderName, "Microsoft-Windows-DNS-Client", StringComparison.Ordinal))
            return;

        var id = (int)data.ID;
        if (id is not (3006 or 3008))
            return;

        var name = data.PayloadByName("QueryName")?.ToString() ?? "";
        if (string.IsNullOrWhiteSpace(name))
            return;

        var type = PayloadInt(data, "QueryType") ?? 1;
        int? status = id == 3008 ? PayloadInt(data, "QueryStatus") : null;
        var addresses = id == 3008 ? PayloadAddresses(data) : Array.Empty<string>();
        _enqueue(new DnsItem(
            data.TimeStamp.ToUniversalTime(),
            id,
            data.ProcessID,
            name,
            type,
            status,
            addresses));
    }

    private static int? PayloadInt(TraceEvent data, string name)
    {
        var value = data.PayloadByName(name);
        return value switch
        {
            int number => number,
            uint number => (int)number,
            long number => (int)number,
            short number => number,
            string text when int.TryParse(text, out var parsed) => parsed,
            _ => null
        };
    }

    private static IReadOnlyList<string> PayloadAddresses(TraceEvent data)
    {
        var value = data.PayloadByName("QueryResults");
        var list = new List<string>();
        switch (value)
        {
            case string text:
                AddAddresses(list, text);
                break;
            case System.Collections.IEnumerable enumerable:
                foreach (var item in enumerable)
                    AddAddresses(list, item?.ToString());
                break;
        }

        return list;
    }

    private static void AddAddresses(List<string> list, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
                continue;
            if (IpFormatting.TryParse(part, out var address))
                list.Add(IpFormatting.Normalize(address));
        }
    }
}
