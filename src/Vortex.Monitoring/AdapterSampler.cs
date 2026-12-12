using System.Net.NetworkInformation;
using System.Net.Sockets;
using Vortex.Core;

namespace Vortex.Monitoring;

internal readonly record struct AdapterSample(long BytesSent, long BytesReceived);

internal static class AdapterSampler
{
    public static AdapterSample Read()
    {
        long sent = 0;
        long received = 0;
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up)
                continue;
            if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            try
            {
                var stats = adapter.GetIPStatistics();
                sent += stats.BytesSent;
                received += stats.BytesReceived;
            }
            catch (NetworkInformationException)
            {
            }
        }

        return new AdapterSample(sent, received);
    }

    public static List<IpNetwork> LocalSubnets()
    {
        var networks = new List<IpNetwork>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up)
                continue;
            if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                var prefix = address.PrefixLength;
                if (prefix <= 0)
                    prefix = address.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
                networks.Add(IpNetwork.From(address.Address, prefix));
            }
        }

        return networks;
    }

    public static HashSet<string> LocalAddresses()
    {
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up)
                continue;

            foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                    addresses.Add(IpFormatting.Normalize(unicast.Address));
            }
        }

        return addresses;
    }
}
