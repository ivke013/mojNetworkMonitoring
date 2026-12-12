namespace Vortex.Core;

public interface IHistoryStore : IAsyncDisposable
{
    void Initialize();
    void AppendClosedFlow(ConnectionObservation flow);
    void AppendDns(DnsObservation query);
    int RetentionDays { get; }
    int CorrelationWindowSeconds { get; }
    bool ReverseDnsEnabled { get; }
    void SaveSettings(int retentionDays, int correlationWindowSeconds, bool reverseDnsEnabled);
    void PurgeExpired();
    void ClearAll();
    IReadOnlyList<ConnectionObservation> SearchFlows(HistoryQuery query);
    void ExportFlows(string path, HistoryQuery query, bool json);
}
