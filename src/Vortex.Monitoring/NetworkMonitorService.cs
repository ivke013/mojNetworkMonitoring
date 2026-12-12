using System.Security.Principal;
using System.Threading.Channels;
using Vortex.Core;

namespace Vortex.Monitoring;

public sealed class NetworkMonitorService : IMonitorService
{
    private readonly IHistoryStore _history;
    private readonly object _gate = new();
    private Channel<CaptureItem> _channel = CreateChannel();
    private FlowEngine? _engine;
    private NetworkEtwSession? _etw;
    private CancellationTokenSource? _cts;
    private Task? _aggregator;
    private Task? _poll;
    private Task? _publish;
    private Task? _etwTask;
    private HashSet<string> _localAddresses = new(StringComparer.OrdinalIgnoreCase);
    private long _queueDrops;
    private bool _running;
    private MonitorSnapshot _current = MonitorSnapshot.Empty;

    public NetworkMonitorService(IHistoryStore history)
    {
        _history = history;
    }

    public MonitorSnapshot Current => _current;

    public event EventHandler<MonitorSnapshot>? SnapshotUpdated;

    public void Start()
    {
        lock (_gate)
        {
            if (_running)
                return;

            _running = true;
            _queueDrops = 0;
            _channel = CreateChannel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _engine = new FlowEngine(_history, Enqueue, () => Interlocked.Read(ref _queueDrops))
            {
                IsElevated = IsAdministrator()
            };
            _engine.SetCorrelationWindow(TimeSpan.FromSeconds(Math.Max(1, _history.CorrelationWindowSeconds)));
            _engine.SetReverseDnsEnabled(_history.ReverseDnsEnabled);
            _engine.MarkRunning(DateTime.UtcNow);
            _etw = new NetworkEtwSession(Enqueue, () => Volatile.Read(ref _localAddresses));
            _aggregator = Task.Run(() => Aggregate(token));
            _poll = Task.Run(() => PollLoop(token));
            _publish = Task.Run(() => PublishLoop(token));
            _etwTask = Task.Run(() => _etw.Run());
        }
    }

    public void Stop()
    {
        Task? aggregator;
        Task? poll;
        Task? publish;
        Task? etwTask;
        Channel<CaptureItem>? channel;
        lock (_gate)
        {
            if (!_running)
                return;

            _cts?.Cancel();
            _etw?.Stop();
            aggregator = _aggregator;
            poll = _poll;
            publish = _publish;
            etwTask = _etwTask;
            channel = _channel;
        }

        try { etwTask?.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
        try { poll?.Wait(TimeSpan.FromSeconds(1)); } catch (AggregateException) { }
        try { publish?.Wait(TimeSpan.FromSeconds(1)); } catch (AggregateException) { }

        if (channel is not null)
        {
            try
            {
                channel.Writer.WriteAsync(new StopFlushItem(DateTime.UtcNow)).AsTask().Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }

            channel.Writer.TryComplete();
        }

        try { aggregator?.Wait(TimeSpan.FromSeconds(3)); } catch (AggregateException) { }

        lock (_gate)
            _running = false;
    }

    public void SetDisplayPaused(bool paused)
    {
        _engine?.SetDisplayPaused(paused);
        Enqueue(new PublishItem());
    }

    public void ClearDisplay() => Enqueue(new ClearItem());

    public void SetDisplayFilter(DisplayFilter filter)
    {
        _engine?.SetFilter(filter);
        Enqueue(new PublishItem());
    }

    public void Follow(FollowRequest request) => Enqueue(new FollowItem(request));

    public void SetCorrelationWindow(TimeSpan window) => _engine?.SetCorrelationWindow(window);

    public void SetReverseDnsEnabled(bool enabled) => _engine?.SetReverseDnsEnabled(enabled);

    public async ValueTask DisposeAsync()
    {
        Stop();
        await Task.CompletedTask;
    }

    private async Task Aggregate(CancellationToken token)
    {
        try
        {
            await foreach (var item in _channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                _engine?.Apply(item);
                if (item is PublishItem or PollItem or StopFlushItem or ClearItem or FollowItem or EtwStatusItem or PtrItem or AdapterItem)
                    Publish();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PollLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                var rows = new List<TableEndpoint>(256);
                if (EndpointTableReader.TryRead(rows))
                {
                    Volatile.Write(ref _localAddresses, AdapterSampler.LocalAddresses());
                    Enqueue(new PollItem(DateTime.UtcNow, rows, AdapterSampler.LocalSubnets()));
                }

                var sample = AdapterSampler.Read();
                Enqueue(new AdapterItem(DateTime.UtcNow, sample.BytesSent, sample.BytesReceived));
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PublishLoop(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                Enqueue(new LossItem(_etw?.ReadEventsLost() ?? 0));
                Enqueue(new PublishItem());
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Publish()
    {
        if (_engine is null)
            return;

        var snapshot = _engine.BuildSnapshot();
        _current = snapshot;
        SnapshotUpdated?.Invoke(this, snapshot);
    }

    private void Enqueue(CaptureItem item)
    {
        if (!_channel.Writer.TryWrite(item))
            Interlocked.Increment(ref _queueDrops);
    }

    private static Channel<CaptureItem> CreateChannel() =>
        Channel.CreateBounded<CaptureItem>(new BoundedChannelOptions(100_000)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
