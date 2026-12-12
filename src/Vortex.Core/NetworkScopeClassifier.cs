using System.Net;
using System.Net.Sockets;

namespace Vortex.Core;

public static class NetworkScopeClassifier
{
    private static readonly IpNetwork Ipv4LinkLocal = IpNetwork.From(IPAddress.Parse("169.254.0.0"), 16);
    private static readonly IpNetwork Ipv4Private10 = IpNetwork.From(IPAddress.Parse("10.0.0.0"), 8);
    private static readonly IpNetwork Ipv4Private172 = IpNetwork.From(IPAddress.Parse("172.16.0.0"), 12);
    private static readonly IpNetwork Ipv4Private192 = IpNetwork.From(IPAddress.Parse("192.168.0.0"), 16);
    private static readonly IpNetwork Ipv4Loopback = IpNetwork.From(IPAddress.Parse("127.0.0.0"), 8);
    private static readonly IpNetwork Ipv4Multicast = IpNetwork.From(IPAddress.Parse("224.0.0.0"), 4);
    private static readonly IpNetwork Ipv6Ula = IpNetwork.From(IPAddress.Parse("fc00::"), 7);
    private static readonly IpNetwork Ipv6LinkLocal = IpNetwork.From(IPAddress.Parse("fe80::"), 10);
    private static readonly IpNetwork Ipv6Multicast = IpNetwork.From(IPAddress.Parse("ff00::"), 8);

    public static NetworkScope Classify(string? address, IReadOnlyList<IpNetwork> localSubnets)
    {
        if (IpFormatting.IsUnspecified(address) || !IpFormatting.TryParse(address!, out var ip))
            return NetworkScope.Unknown;

        if (IPAddress.IsLoopback(ip) || Ipv4Loopback.Contains(ip))
            return NetworkScope.Loopback;

        if (IsLan(ip) || localSubnets.Any(network => network.Contains(ip)))
            return NetworkScope.Lan;

        if (ip.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
            return NetworkScope.Internet;

        return NetworkScope.Unknown;
    }

    private static bool IsLan(IPAddress ip)
    {
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            if (ip.Equals(IPAddress.Broadcast))
                return true;

            return Ipv4LinkLocal.Contains(ip)
                || Ipv4Private10.Contains(ip)
                || Ipv4Private172.Contains(ip)
                || Ipv4Private192.Contains(ip)
                || Ipv4Multicast.Contains(ip);
        }

        return Ipv6Ula.Contains(ip) || Ipv6LinkLocal.Contains(ip) || Ipv6Multicast.Contains(ip);
    }
}
