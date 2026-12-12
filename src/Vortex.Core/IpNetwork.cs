using System.Net;
using System.Net.Sockets;

namespace Vortex.Core;

public readonly record struct IpNetwork(byte[] Prefix, int PrefixLength)
{
    public bool Contains(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length != Prefix.Length || PrefixLength < 0 || PrefixLength > bytes.Length * 8)
            return false;

        var fullBytes = PrefixLength / 8;
        var remainingBits = PrefixLength % 8;
        for (var i = 0; i < fullBytes; i++)
        {
            if (bytes[i] != Prefix[i])
                return false;
        }

        if (remainingBits == 0)
            return true;

        var mask = (byte)(0xFF << (8 - remainingBits));
        return (bytes[fullBytes] & mask) == (Prefix[fullBytes] & mask);
    }

    public static IpNetwork From(IPAddress address, int prefixLength)
    {
        var bytes = address.GetAddressBytes();
        var prefix = new byte[bytes.Length];
        var fullBytes = Math.Clamp(prefixLength, 0, bytes.Length * 8) / 8;
        var remainingBits = prefixLength % 8;
        Array.Copy(bytes, prefix, fullBytes);
        if (remainingBits != 0 && fullBytes < bytes.Length)
        {
            var mask = (byte)(0xFF << (8 - remainingBits));
            prefix[fullBytes] = (byte)(bytes[fullBytes] & mask);
        }

        return new IpNetwork(prefix, prefixLength);
    }
}

public static class IpFormatting
{
    public static string Normalize(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            address = new IPAddress(address.GetAddressBytes());

        return address.ToString();
    }

    public static bool IsUnspecified(string? address) =>
        string.IsNullOrEmpty(address) || address is "0.0.0.0" or "::";

    public static bool TryParse(string text, out IPAddress address)
    {
        if (IPAddress.TryParse(text, out var parsed) && parsed is not null)
        {
            address = parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4() : parsed;
            return true;
        }

        address = IPAddress.None;
        return false;
    }
}
