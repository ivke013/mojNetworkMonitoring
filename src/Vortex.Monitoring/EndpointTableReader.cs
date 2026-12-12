using System.Net;
using System.Runtime.InteropServices;
using Vortex.Core;

namespace Vortex.Monitoring;

internal sealed class TableEndpoint
{
    public TransportProtocol Transport { get; init; }
    public int ProcessId { get; init; }
    public string LocalAddress { get; init; } = "";
    public int LocalPort { get; init; }
    public string RemoteAddress { get; init; } = "";
    public int RemotePort { get; init; }
    public string? TcpState { get; init; }
    public bool IsListener { get; init; }
}

internal static class EndpointTableReader
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const int ErrorInsufficientBuffer = 122;

    public static bool TryRead(List<TableEndpoint> rows)
    {
        var any = false;
        any |= ReadTcp(rows, AfInet, ipv6: false);
        any |= ReadTcp(rows, AfInet6, ipv6: true);
        any |= ReadUdp(rows, AfInet, ipv6: false);
        any |= ReadUdp(rows, AfInet6, ipv6: true);
        return any;
    }

    private static bool ReadTcp(List<TableEndpoint> rows, int family, bool ipv6)
    {
        var bytes = Query((IntPtr buffer, ref int size) =>
            GetExtendedTcpTable(buffer, ref size, false, family, TcpTableOwnerPidAll, 0));
        if (bytes is null)
            return false;

        var count = BitConverter.ToInt32(bytes, 0);
        var rowSize = ipv6 ? 56 : 24;
        for (var i = 0; i < count; i++)
        {
            var offset = 4 + (i * rowSize);
            if (offset + rowSize > bytes.Length)
                break;

            string local;
            string remote;
            int localPort;
            int remotePort;
            uint state;
            int pid;
            if (ipv6)
            {
                local = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset, 16)));
                localPort = ReadPort(bytes, offset + 20);
                remote = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset + 24, 16)));
                remotePort = ReadPort(bytes, offset + 44);
                state = BitConverter.ToUInt32(bytes, offset + 48);
                pid = BitConverter.ToInt32(bytes, offset + 52);
            }
            else
            {
                local = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset + 4, 4)));
                localPort = ReadPort(bytes, offset + 8);
                remote = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset + 12, 4)));
                remotePort = ReadPort(bytes, offset + 16);
                state = BitConverter.ToUInt32(bytes, offset);
                pid = BitConverter.ToInt32(bytes, offset + 20);
            }

            var stateName = TcpStateName(state);
            var listener = state == 2 || IpFormatting.IsUnspecified(remote);
            rows.Add(new TableEndpoint
            {
                Transport = TransportProtocol.Tcp,
                ProcessId = pid,
                LocalAddress = local,
                LocalPort = localPort,
                RemoteAddress = listener ? "" : remote,
                RemotePort = listener ? 0 : remotePort,
                TcpState = stateName,
                IsListener = listener
            });
        }

        return true;
    }

    private static bool ReadUdp(List<TableEndpoint> rows, int family, bool ipv6)
    {
        var bytes = Query((IntPtr buffer, ref int size) =>
            GetExtendedUdpTable(buffer, ref size, false, family, UdpTableOwnerPid, 0));
        if (bytes is null)
            return false;

        var count = BitConverter.ToInt32(bytes, 0);
        var rowSize = ipv6 ? 28 : 12;
        for (var i = 0; i < count; i++)
        {
            var offset = 4 + (i * rowSize);
            if (offset + rowSize > bytes.Length)
                break;

            string local;
            int localPort;
            int pid;
            if (ipv6)
            {
                local = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset, 16)));
                localPort = ReadPort(bytes, offset + 20);
                pid = BitConverter.ToInt32(bytes, offset + 24);
            }
            else
            {
                local = IpFormatting.Normalize(new IPAddress(bytes.AsSpan(offset, 4)));
                localPort = ReadPort(bytes, offset + 4);
                pid = BitConverter.ToInt32(bytes, offset + 8);
            }

            rows.Add(new TableEndpoint
            {
                Transport = TransportProtocol.Udp,
                ProcessId = pid,
                LocalAddress = local,
                LocalPort = localPort,
                RemoteAddress = "",
                RemotePort = 0,
                IsListener = true
            });
        }

        return true;
    }

    private static byte[]? Query(TableCall call)
    {
        var size = 0;
        call(IntPtr.Zero, ref size);
        if (size <= 0)
            return null;

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            var error = call(buffer, ref size);
            if (error == ErrorInsufficientBuffer)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal(size);
                error = call(buffer, ref size);
            }

            if (error != 0 || size <= 0)
                return null;

            var bytes = new byte[size];
            Marshal.Copy(buffer, bytes, 0, size);
            return bytes;
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(buffer);
        }
    }

    private static int ReadPort(byte[] bytes, int offset) => (bytes[offset] << 8) | bytes[offset + 1];

    private static string TcpStateName(uint state) => state switch
    {
        1 => "Closed",
        2 => "Listen",
        3 => "SynSent",
        4 => "SynReceived",
        5 => "Established",
        6 => "FinWait1",
        7 => "FinWait2",
        8 => "CloseWait",
        9 => "Closing",
        10 => "LastAck",
        11 => "TimeWait",
        12 => "DeleteTcb",
        _ => state.ToString()
    };

    private delegate uint TableCall(IntPtr buffer, ref int size);

    [DllImport("iphlpapi.dll", SetLastError = false)]
    private static extern uint GetExtendedTcpTable(
        IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = false)]
    private static extern uint GetExtendedUdpTable(
        IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);
}
