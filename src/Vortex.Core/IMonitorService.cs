namespace Vortex.Core;

public interface IMonitorService : IAsyncDisposable
{
    MonitorSnapshot Current { get; }
    event EventHandler<MonitorSnapshot>? SnapshotUpdated;

    void Start();
    void Stop();
    void SetDisplayPaused(bool paused);
    void ClearDisplay();
    void SetDisplayFilter(DisplayFilter filter);
    void Follow(FollowRequest request);
    void SetCorrelationWindow(TimeSpan window);
    void SetReverseDnsEnabled(bool enabled);
}
