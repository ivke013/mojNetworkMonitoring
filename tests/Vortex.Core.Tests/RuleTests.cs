using System.Net;
using Vortex.Core;

namespace Vortex.Core.Tests;

public class RuleTests
{
    [Theory]
    [InlineData("127.0.0.1", NetworkScope.Loopback)]
    [InlineData("::1", NetworkScope.Loopback)]
    [InlineData("10.1.2.3", NetworkScope.Lan)]
    [InlineData("192.168.0.20", NetworkScope.Lan)]
    [InlineData("172.16.4.1", NetworkScope.Lan)]
    [InlineData("169.254.1.1", NetworkScope.Lan)]
    [InlineData("100.64.1.1", NetworkScope.Internet)]
    [InlineData("1.1.1.1", NetworkScope.Internet)]
    [InlineData("fd12::1", NetworkScope.Lan)]
    [InlineData("2001:4860:4860::8888", NetworkScope.Internet)]
    public void ClassifiesAddressScope(string address, NetworkScope expected)
    {
        Assert.Equal(expected, NetworkScopeClassifier.Classify(address, Array.Empty<IpNetwork>()));
    }

    [Fact]
    public void LocalSubnetBeatsPublicRange()
    {
        var subnet = IpNetwork.From(IPAddress.Parse("203.0.113.10"), 24);
        Assert.Equal(NetworkScope.Lan, NetworkScopeClassifier.Classify("203.0.113.20", new[] { subnet }));
    }

    [Fact]
    public void UnspecifiedAddressIsUnknown()
    {
        Assert.Equal(NetworkScope.Unknown, NetworkScopeClassifier.Classify("0.0.0.0", Array.Empty<IpNetwork>()));
    }

    [Fact]
    public void PortHintIsAbsentForUnknownPorts()
    {
        Assert.Equal("HTTPS", PortHints.Infer(TransportProtocol.Tcp, 443));
        Assert.Equal("HTTPS/QUIC", PortHints.Infer(TransportProtocol.Udp, 443));
        Assert.Null(PortHints.Infer(TransportProtocol.Tcp, 54321));
    }

    [Fact]
    public void BytesStayBlankWithoutASource()
    {
        var (sent, received, origin) = ByteAccounting.Project(false, false, 0, 0);
        Assert.Null(sent);
        Assert.Null(received);
        Assert.Equal(DataOrigin.Unavailable, origin);
    }

    [Fact]
    public void LostEventsMarkBytesApproximate()
    {
        var (sent, _, origin) = ByteAccounting.Project(true, true, 20, 0);
        Assert.Equal(20, sent);
        Assert.Equal(DataOrigin.Approximate, origin);
    }

    [Fact]
    public void CsvEscapesQuotesAndCommas()
    {
        Assert.Equal("\"a,b\"", CsvFormat.Field("a,b"));
        Assert.Equal("\"say \"\"hi\"\"\"", CsvFormat.Field("say \"hi\""));
    }

    [Fact]
    public void HighConfidenceRequiresOneDomainBeforeTheConnection()
    {
        var start = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var answers = new[]
        {
            Answer("example.com", start.AddSeconds(-10), "1.2.3.4")
        };

        var match = DnsCorrelator.Correlate(10, 99, "1.2.3.4", start, true, TimeSpan.FromSeconds(120), answers);
        Assert.Equal(CorrelationConfidence.High, match.Confidence);
        Assert.Equal("example.com", Assert.Single(match.Domains));
    }

    [Fact]
    public void TwoDomainsForTheSameAddressStayAmbiguous()
    {
        var start = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var answers = new[]
        {
            Answer("one.example", start.AddSeconds(-5), "1.2.3.4"),
            Answer("two.example", start.AddSeconds(-4), "1.2.3.4")
        };

        var match = DnsCorrelator.Correlate(10, 99, "1.2.3.4", start, true, TimeSpan.FromSeconds(120), answers);
        Assert.Equal(CorrelationConfidence.Ambiguous, match.Confidence);
        Assert.Equal(2, match.Domains.Count);
    }

    [Fact]
    public void UnknownStartCannotBeHighConfidence()
    {
        var now = DateTime.UtcNow;
        var answers = new[] { Answer("example.com", now, "1.2.3.4") };
        var match = DnsCorrelator.Correlate(10, 99, "1.2.3.4", null, false, TimeSpan.FromSeconds(120), answers);
        Assert.Equal(CorrelationConfidence.Low, match.Confidence);
    }

    [Fact]
    public void DifferentProcessDoesNotCorrelate()
    {
        var start = DateTime.UtcNow;
        var answers = new[] { Answer("example.com", start.AddSeconds(-1), "1.2.3.4", processId: 8) };
        var match = DnsCorrelator.Correlate(10, 99, "1.2.3.4", start, true, TimeSpan.FromSeconds(120), answers);
        Assert.Equal(CorrelationConfidence.None, match.Confidence);
    }

    private static DnsAnswer Answer(string name, DateTime at, string address, int processId = 10) => new()
    {
        QueryName = name,
        ProcessId = processId,
        ProcessStartTicks = 99,
        ObservedAtUtc = at,
        QueryType = 1,
        Success = true,
        Addresses = new[] { address }
    };
}
