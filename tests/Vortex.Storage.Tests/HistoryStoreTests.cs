using Vortex.Core;
using Vortex.Storage;

namespace Vortex.Storage.Tests;

public class HistoryStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "vortex-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteHistoryStore _store;

    public HistoryStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _store = new SqliteHistoryStore(Path.Combine(_directory, "history.db"));
        _store.Initialize();
    }

    [Fact]
    public void SearchFindsProcessDomainAndAddress()
    {
        _store.AppendClosedFlow(Sample("chrome", "1.2.3.4", "news.example"));
        _store.AppendClosedFlow(Sample("code", "8.8.8.8", "dns.example"));
        _store.Flush();

        Assert.Single(_store.SearchFlows(new HistoryQuery { Text = "chrome" }));
        Assert.Single(_store.SearchFlows(new HistoryQuery { Text = "news.example" }));
        Assert.Single(_store.SearchFlows(new HistoryQuery { Text = "8.8.8.8" }));
    }

    [Fact]
    public void RetentionDeletesOlderRows()
    {
        _store.SaveSettings(1, 120, true);
        _store.AppendClosedFlow(Sample("old", "1.1.1.1", "old.example", DateTime.UtcNow.AddDays(-3)));
        _store.Flush();
        _store.PurgeExpired();

        Assert.Empty(_store.SearchFlows(new HistoryQuery { Text = "old" }));
    }

    [Fact]
    public void CsvExportEscapesProcessNames()
    {
        var path = Path.Combine(_directory, "out.csv");
        _store.AppendClosedFlow(Sample("a,b", "9.9.9.9", "comma.example"));
        _store.Flush();
        _store.ExportFlows(path, new HistoryQuery(), false);

        var text = File.ReadAllText(path);
        Assert.Contains("\"a,b\"", text);
        Assert.DoesNotContain("command", text, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _store.DisposeAsync().AsTask().Wait();
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
        }
    }

    private static ConnectionObservation Sample(string process, string address, string domain, DateTime? ended = null) => new()
    {
        Key = Guid.NewGuid().ToString("N"),
        Transport = TransportProtocol.Tcp,
        ProcessId = 42,
        ProcessStartTicks = 7,
        ProcessName = process,
        LocalAddress = "10.0.0.2",
        LocalPort = 50000,
        RemoteAddress = address,
        RemotePort = 443,
        PortHint = "HTTPS",
        Direction = FlowDirection.Outbound,
        DirectionOrigin = DataOrigin.Observed,
        BytesSent = 10,
        BytesReceived = 20,
        BytesOrigin = DataOrigin.Observed,
        StartedAtUtc = (ended ?? DateTime.UtcNow).AddMinutes(-1),
        StartOrigin = DataOrigin.Observed,
        EndedAtUtc = ended ?? DateTime.UtcNow,
        EndOrigin = DataOrigin.Observed,
        EndReason = FlowEndReason.Disconnect,
        Scope = NetworkScope.Internet,
        DomainConfidence = CorrelationConfidence.High,
        Domains = new[] { domain }
    };
}
