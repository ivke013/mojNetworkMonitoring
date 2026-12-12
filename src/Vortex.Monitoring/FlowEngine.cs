using System.Net;
using System.Net.Sockets;
using Vortex.Core;

namespace Vortex.Monitoring;

internal sealed class FlowEngine
{
    private const int MaxFlows = 20_000;
    private const int MaxDnsRows = 2_000;
    private const int MaxAnswers = 50_000;
    private readonly IHistoryStore _history;
    private readonly ProcessInspector _processes;
    private readonly Action<CaptureItem> _enqueue;
    private readonly Func<long> _queueDrops;
    private readonly Dictionary<FlowKey, LiveFlow> _flows = new();
    private readonly Dictionary<string, ClosedApp> _closedApps = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<DnsObservation> _dnsRows = new();
    private readonly Dictionary<string, List<DnsAnswer>> _answersByIp = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _ptrCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ptrPending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<double> _sendRates = new();
    private readonly Queue<double> _receiveRates = new();
    private List<IpNetwork> _subnets = new();
    private FollowRequest _follow = new();
    private int _generation;
    private int _answerCount;
    private long _eventsLost;
    private long _adapterSent;
    private long _adapterReceived;
    private double? _sendRate;
    private double? _receiveRate;
    private AdapterSample _previousSample;
    private DateTime _previousSampleUtc;
    private bool _hasSample;
    private bool _etwActive;
    private string? _etwError;
    private bool _running;
    private DateTime? _startedUtc;

    public FlowEngine(IHistoryStore history, Action<CaptureItem> enqueue, Func<long> queueDrops)
    {
        _history = history;
        _enqueue = enqueue;
        _queueDrops = queueDrops;
        _processes = new ProcessInspector(() => enqueue(new PublishItem()));
    }

    private readonly object _settingsGate = new();
    private bool _displayPaused;
    private bool _reverseDnsEnabled = true;
    private DisplayFilter _filter = new();
    private TimeSpan _correlationWindow = TimeSpan.FromSeconds(120);

    public bool IsElevated { get; set; }

    public void SetDisplayPaused(bool paused)
    {
        lock (_settingsGate)
            _displayPaused = paused;
    }

    public void SetReverseDnsEnabled(bool enabled)
    {
        lock (_settingsGate)
            _reverseDnsEnabled = enabled;
    }

    public void SetFilter(DisplayFilter filter)
    {
        lock (_settingsGate)
            _filter = filter;
    }

    public void SetCorrelationWindow(TimeSpan window)
    {
        lock (_settingsGate)
            _correlationWindow = window;
    }

    public void MarkRunning(DateTime utc)
    {
        _running = true;
        _startedUtc = utc;
    }

    public void Apply(CaptureItem item)
    {
        switch (item)
        {
            case PollItem poll:
                OnPoll(poll);
                break;
            case TransportItem transport:
                OnTransport(transport);
                break;
            case DnsItem dns:
                OnDns(dns);
                break;
            case ProcessLifeItem life:
                OnProcess(life);
                break;
            case LossItem loss:
                OnLoss(loss.TotalLost);
                break;
            case AdapterItem adapter:
                OnAdapter(adapter);
                break;
            case PtrItem ptr:
                OnPtr(ptr);
                break;
            case FollowItem follow:
                OnFollow(follow.Request);
                break;
            case EtwStatusItem status:
                _etwActive = status.Active;
                _etwError = status.Error;
                break;
            case ClearItem:
                _flows.Clear();
                _closedApps.Clear();
                _dnsRows.Clear();
                break;
            case StopFlushItem stop:
                FlushStop(stop.Utc);
                break;
        }
    }

    public MonitorSnapshot BuildSnapshot()
    {
        bool paused;
        bool reverseDns;
        DisplayFilter filter;
        lock (_settingsGate)
        {
            paused = _displayPaused;
            reverseDns = _reverseDnsEnabled;
            filter = _filter;
        }

        var now = DateTime.UtcNow;
        DropExpired(now);
        var activeFlows = 0;
        var processes = new HashSet<(int Pid, long Start)>();
        foreach (var flow in _flows.Values)
        {
            if (!IsActive(flow, now))
                continue;
            activeFlows++;
            processes.Add((flow.ProcessId, flow.ProcessStartTicks));
            if (reverseDns)
                QueueReverseDns(flow);
        }

        var includeRows = !paused;
        IReadOnlyList<ConnectionObservation> flows = Array.Empty<ConnectionObservation>();
        IReadOnlyList<DnsObservation> dns = Array.Empty<DnsObservation>();
        IReadOnlyList<ApplicationObservation> apps = Array.Empty<ApplicationObservation>();
        IReadOnlyList<ApplicationObservation> top = Array.Empty<ApplicationObservation>();
        if (includeRows)
        {
            flows = _flows.Values
                .Select(flow => ToObservation(flow, now))
                .Where(filter.Matches)
                .OrderByDescending(flow => flow.StartedAtUtc ?? DateTime.MinValue)
                .ToArray();
            dns = _dnsRows.ToArray();
            var applications = BuildApplications(now);
            apps = applications;
            top = applications
                .Where(app => app.BytesOrigin != DataOrigin.Unavailable)
                .OrderByDescending(app => (app.BytesSent ?? 0) + (app.BytesReceived ?? 0))
                .Take(10)
                .ToArray();
        }

        return new MonitorSnapshot
        {
            IncludesRows = includeRows,
            Flows = flows,
            DnsQueries = dns,
            Applications = apps,
            TopApplications = top,
            Status = new MonitorStatus
            {
                IsRunning = _running,
                IsEtwActive = _etwActive,
                EtwError = _etwError,
                EventsLost = _eventsLost,
                QueueDrops = _queueDrops(),
                DisplayPaused = paused,
                IsElevated = IsElevated,
                StartedAtUtc = _startedUtc,
                FollowMode = _follow.Mode,
                FollowLabel = _follow.Mode == ProcessFollowMode.All ? null : _follow.Label,
                AdapterBytesSent = _adapterSent,
                AdapterBytesReceived = _adapterReceived,
                SendBytesPerSecond = _sendRate,
                ReceiveBytesPerSecond = _receiveRate,
                ActiveConnections = activeFlows,
                ActiveProcesses = processes.Count,
                SendRateHistory = _sendRates.ToArray(),
                ReceiveRateHistory = _receiveRates.ToArray(),
                ReverseDnsEnabled = reverseDns
            }
        };
    }

    private void OnPoll(PollItem poll)
    {
        _generation++;
        _subnets = poll.Subnets;
        var seen = new HashSet<FlowKey>();
        foreach (var row in poll.Rows)
        {
            var image = _processes.Resolve(row.ProcessId);
            if (!Accepts(image))
                continue;

            var remote = row.IsListener ? "" : row.RemoteAddress;
            var key = new FlowKey(row.Transport, row.LocalAddress, row.LocalPort, remote, row.IsListener ? 0 : row.RemotePort);
            seen.Add(key);
            var created = !_flows.TryGetValue(key, out var flow);
            flow ??= Create(key, row.Transport, image, poll.Utc, DataOrigin.FirstSeen);
            flow.LastPollGeneration = _generation;
            flow.Misses = 0;
            flow.TcpState = row.TcpState;
            flow.IsListener = row.IsListener;
            flow.ProcessId = image.ProcessId;
            flow.ProcessStartTicks = image.StartTicks;
            flow.ProcessName = image.Name;
            flow.ExecutablePath = image.Path;
            flow.Scope = row.IsListener
                ? NetworkScope.Unknown
                : NetworkScopeClassifier.Classify(flow.RemoteAddress, _subnets);
            if (created)
                _flows[key] = flow;
            else if (!flow.Closed)
                Recorrelate(flow);
        }

        foreach (var flow in _flows.Values.ToArray())
        {
            if (flow.Closed)
                continue;
            if (flow.Transport == TransportProtocol.Udp && !flow.IsListener)
            {
                if (poll.Utc - flow.LastActivityUtc > TimeSpan.FromSeconds(30))
                    Close(flow, poll.Utc, DataOrigin.Approximate, FlowEndReason.Disappeared);
                continue;
            }

            if (flow.LastPollGeneration != _generation)
            {
                if (flow.BytesTracked && poll.Utc - flow.LastActivityUtc < TimeSpan.FromSeconds(5))
                    continue;

                flow.Misses++;
                if (flow.Misses >= 2)
                    Close(flow, poll.Utc, DataOrigin.Approximate, FlowEndReason.Disappeared);
            }
        }

        Trim();
    }

    private void OnTransport(TransportItem item)
    {
        var image = item.ProcessId > 0 ? _processes.Resolve(item.ProcessId) : new ProcessImage();
        if (item.ProcessId > 0 && !Accepts(image))
            return;

        var key = new FlowKey(item.Protocol, item.LocalAddress, item.LocalPort, item.RemoteAddress, item.RemotePort);
        _flows.TryGetValue(key, out var flow);
        if (item.Kind == PacketKind.Disconnect)
        {
            flow ??= Create(key, item.Protocol, image, item.Utc, DataOrigin.Unavailable);
            _flows[key] = flow;
            AssignProcess(flow, image);
            flow.IsListener = false;
            flow.Scope = NetworkScopeClassifier.Classify(flow.RemoteAddress, _subnets);
            flow.TcpState = "Closed";
            Close(flow, item.Utc, DataOrigin.Observed, FlowEndReason.Disconnect);
            return;
        }

        var created = flow is null;
        flow ??= Create(key, item.Protocol, image, item.Utc, DataOrigin.FirstSeen);
        _flows[key] = flow;
        if (flow.Closed)
            return;

        AssignProcess(flow, image);
        flow.IsListener = false;
        flow.LastActivityUtc = item.Utc;
        flow.Scope = NetworkScopeClassifier.Classify(flow.RemoteAddress, _subnets);
        if (item.Kind is PacketKind.Connect or PacketKind.Accept && flow.StartOrigin != DataOrigin.Observed)
        {
            flow.StartedAtUtc = item.Utc;
            flow.StartOrigin = DataOrigin.Observed;
            flow.Direction = item.Kind == PacketKind.Connect ? FlowDirection.Outbound : FlowDirection.Inbound;
            flow.DirectionOrigin = DataOrigin.Observed;
        }

        if (item.Kind is PacketKind.Send or PacketKind.Receive)
        {
            flow.BytesTracked = true;
            if (item.Kind == PacketKind.Send)
                flow.BytesSent += item.Size;
            else
                flow.BytesReceived += item.Size;

            if (item.Protocol == TransportProtocol.Udp && flow.Direction == FlowDirection.Unknown)
            {
                flow.Direction = item.Kind == PacketKind.Send ? FlowDirection.Outbound : FlowDirection.Inbound;
                flow.DirectionOrigin = DataOrigin.Inferred;
            }
        }

        if (created || flow.DomainConfidence == CorrelationConfidence.None)
            Recorrelate(flow);
        Trim();
    }

    private void OnDns(DnsItem item)
    {
        var image = item.ProcessId > 0 ? _processes.Resolve(item.ProcessId) : null;
        if (image is not null && !Accepts(image))
            return;

        var processOrigin = item.ProcessId > 0 && image is { StartTicks: > 0 }
            ? DataOrigin.Observed
            : DataOrigin.Unavailable;
        var completed = item.EventId == 3008;
        DnsObservation? stored = null;
        var updated = false;
        if (completed)
        {
            for (var node = _dnsRows.Last; node is not null; node = node.Previous)
            {
                var row = node.Value;
                if (row.Completed)
                    continue;
                if (row.ProcessId != (item.ProcessId > 0 ? item.ProcessId : null))
                    continue;
                if (!string.Equals(row.QueryName, item.QueryName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (row.QueryType != item.QueryType)
                    continue;
                if (item.Utc - row.ObservedAtUtc > TimeSpan.FromSeconds(30))
                    break;

                stored = CopyDns(row, item, image, processOrigin, completed: true);
                node.Value = stored;
                updated = true;
                break;
            }
        }

        if (!updated)
        {
            stored = new DnsObservation
            {
                ObservedAtUtc = item.Utc,
                ProcessId = item.ProcessId > 0 ? item.ProcessId : null,
                ProcessStartTicks = image?.StartTicks ?? 0,
                ProcessName = image?.Name,
                QueryName = item.QueryName,
                QueryType = item.QueryType,
                QueryTypeName = DnsVocabulary.TypeName(item.QueryType),
                StatusCode = completed ? item.StatusCode : null,
                StatusName = completed ? DnsVocabulary.StatusName(item.StatusCode) : "U toku",
                Addresses = item.Addresses,
                Completed = completed,
                ProcessOrigin = processOrigin
            };
            _dnsRows.AddLast(stored);
            while (_dnsRows.Count > MaxDnsRows)
                _dnsRows.RemoveFirst();
        }

        if (stored is { Completed: true })
            _history.AppendDns(stored);

        if (!completed || item.StatusCode != 0 || image is null || image.StartTicks == 0 || !DnsVocabulary.IsAddressQuery(item.QueryType))
            return;

        var answer = new DnsAnswer
        {
            QueryName = item.QueryName,
            ProcessId = image.ProcessId,
            ProcessStartTicks = image.StartTicks,
            ObservedAtUtc = item.Utc,
            QueryType = item.QueryType,
            Success = true,
            Addresses = item.Addresses
        };
        foreach (var address in item.Addresses)
        {
            if (!_answersByIp.TryGetValue(address, out var list))
            {
                list = new List<DnsAnswer>();
                _answersByIp[address] = list;
            }

            list.Add(answer);
            _answerCount++;
        }

        if (_answerCount > MaxAnswers)
            TrimAnswers();

        foreach (var flow in _flows.Values)
        {
            if (!flow.Closed && flow.ProcessId == image.ProcessId && item.Addresses.Contains(flow.RemoteAddress))
                Recorrelate(flow);
        }
    }

    private void OnProcess(ProcessLifeItem item)
    {
        if (item.Started)
        {
            var previousTicks = _processes.TryGet(item.ProcessId, out var previous) ? previous.StartTicks : 0;
            var image = _processes.ObserveStart(item.ProcessId, item.Utc, item.Name, item.Path);
            if (previousTicks != 0 && previousTicks != image.StartTicks)
            {
                foreach (var flow in _flows.Values.ToArray())
                {
                    if (!flow.Closed && flow.ProcessId == item.ProcessId && flow.ProcessStartTicks == previousTicks)
                        Close(flow, item.Utc, DataOrigin.Approximate, FlowEndReason.Disappeared);
                }
            }
        }
        else if (_processes.TryGet(item.ProcessId, out var image))
        {
            _processes.ObserveStop(item.ProcessId, image.StartTicks);
        }
    }

    private void OnLoss(long totalLost)
    {
        if (totalLost <= _eventsLost)
            return;

        _eventsLost = totalLost;
        foreach (var flow in _flows.Values)
        {
            if (!flow.Closed)
                flow.LossDuringFlow = true;
        }
    }

    private void OnAdapter(AdapterItem item)
    {
        _adapterSent = item.Sent;
        _adapterReceived = item.Received;
        if (_hasSample)
        {
            var seconds = (item.Utc - _previousSampleUtc).TotalSeconds;
            if (seconds > 0.2 && item.Sent >= _previousSample.BytesSent && item.Received >= _previousSample.BytesReceived)
            {
                _sendRate = (item.Sent - _previousSample.BytesSent) / seconds;
                _receiveRate = (item.Received - _previousSample.BytesReceived) / seconds;
                PushRate(_sendRates, _sendRate.Value);
                PushRate(_receiveRates, _receiveRate.Value);
            }
            else
            {
                _sendRate = null;
                _receiveRate = null;
            }
        }

        _previousSample = new AdapterSample(item.Sent, item.Received);
        _previousSampleUtc = item.Utc;
        _hasSample = true;
    }

    private void OnPtr(PtrItem item)
    {
        _ptrPending.Remove(item.Address);
        _ptrCache[item.Address] = item.Hostname;
        if (string.IsNullOrWhiteSpace(item.Hostname))
            return;

        foreach (var flow in _flows.Values)
        {
            if (flow.HostnameSource == HostnameSource.ForwardDns)
                continue;
            if (!string.Equals(flow.RemoteAddress, item.Address, StringComparison.OrdinalIgnoreCase))
                continue;
            flow.Hostname = item.Hostname;
            flow.HostnameSource = HostnameSource.ReverseDns;
        }
    }

    private void OnFollow(FollowRequest request)
    {
        _follow = request;
        if (request.Mode == ProcessFollowMode.All)
            return;

        foreach (var flow in _flows.Values.ToArray())
        {
            if (flow.Closed)
                continue;
            var image = new ProcessImage
            {
                ProcessId = flow.ProcessId,
                StartTicks = flow.ProcessStartTicks,
                Path = flow.ExecutablePath,
                Name = flow.ProcessName
            };
            if (!Accepts(image))
                Close(flow, DateTime.UtcNow, DataOrigin.Approximate, FlowEndReason.MonitoringStopped);
        }
    }

    private void FlushStop(DateTime utc)
    {
        foreach (var flow in _flows.Values.ToArray())
        {
            if (!flow.Closed && !flow.IsListener)
                Close(flow, utc, DataOrigin.Observed, FlowEndReason.MonitoringStopped);
        }

        _running = false;
        _etwActive = false;
    }

    private void Recorrelate(LiveFlow flow)
    {
        if (flow.IsListener || IpFormatting.IsUnspecified(flow.RemoteAddress))
            return;
        if (!_answersByIp.TryGetValue(flow.RemoteAddress, out var answers))
            return;

        TimeSpan window;
        lock (_settingsGate)
            window = _correlationWindow;

        var match = DnsCorrelator.Correlate(
            flow.ProcessId,
            flow.ProcessStartTicks,
            flow.RemoteAddress,
            flow.StartedAtUtc,
            flow.StartOrigin == DataOrigin.Observed,
            window,
            answers);

        flow.DomainConfidence = match.Confidence;
        flow.Domains = match.Domains;
        if (match.Confidence == CorrelationConfidence.High && match.Domains.Count == 1)
        {
            flow.Hostname = match.Domains[0];
            flow.HostnameSource = HostnameSource.ForwardDns;
        }
        else if (flow.HostnameSource == HostnameSource.ForwardDns)
        {
            flow.Hostname = null;
            flow.HostnameSource = HostnameSource.None;
        }
    }

    private void Close(LiveFlow flow, DateTime utc, DataOrigin origin, FlowEndReason reason)
    {
        if (flow.Closed)
            return;

        flow.Closed = true;
        flow.EndedAtUtc = utc;
        flow.EndOrigin = origin;
        flow.EndReason = reason;
        flow.RecentlyClosedUntil = utc.AddSeconds(2);
        if (!flow.IsListener)
        {
            var observation = ToObservation(flow, utc);
            RememberClosed(observation);
            _history.AppendClosedFlow(observation);
        }
    }

    private void RememberClosed(ConnectionObservation flow)
    {
        var key = GroupKey(flow.ExecutablePath, flow.ProcessName);
        if (!_closedApps.TryGetValue(key, out var bucket))
        {
            bucket = new ClosedApp { GroupKey = key, Name = flow.ProcessName, ExecutablePath = flow.ExecutablePath };
            _closedApps[key] = bucket;
        }

        bucket.Name = string.IsNullOrWhiteSpace(bucket.Name) ? flow.ProcessName : bucket.Name;
        bucket.ExecutablePath ??= flow.ExecutablePath;
        bucket.FileVersion ??= flow.FileVersion;
        if (flow.PublisherStatus != PublisherStatus.Unavailable)
        {
            bucket.PublisherStatus = flow.PublisherStatus;
            bucket.Publisher = flow.Publisher;
        }

        if (flow.BytesOrigin != DataOrigin.Unavailable)
        {
            bucket.Tracked = true;
            bucket.Sent += flow.BytesSent ?? 0;
            bucket.Received += flow.BytesReceived ?? 0;
            if (flow.BytesOrigin == DataOrigin.Approximate)
                bucket.Approximate = true;
        }

        if (!IpFormatting.IsUnspecified(flow.RemoteAddress))
            bucket.Addresses.Add(flow.RemoteAddress);
        foreach (var domain in flow.Domains)
            bucket.Domains[domain] = Stronger(bucket.Domains.GetValueOrDefault(domain), flow.DomainConfidence);
    }

    private List<ApplicationObservation> BuildApplications(DateTime now)
    {
        var map = new Dictionary<string, AppBuilder>(StringComparer.OrdinalIgnoreCase);
        foreach (var closed in _closedApps.Values)
            map[closed.GroupKey] = AppBuilder.FromClosed(closed);

        foreach (var flow in _flows.Values)
        {
            var key = GroupKey(flow.ExecutablePath, flow.ProcessName);
            if (!map.TryGetValue(key, out var builder))
            {
                builder = new AppBuilder { GroupKey = key, Name = flow.ProcessName, ExecutablePath = flow.ExecutablePath };
                map[key] = builder;
            }

            builder.Absorb(flow, now);
        }

        return map.Values.Select(builder => builder.Build()).OrderByDescending(app => (app.BytesSent ?? 0) + (app.BytesReceived ?? 0)).ToList();
    }

    private void QueueReverseDns(LiveFlow flow)
    {
        if (flow.HostnameSource == HostnameSource.ForwardDns || flow.Scope != NetworkScope.Internet)
            return;
        if (IpFormatting.IsUnspecified(flow.RemoteAddress))
            return;
        if (_ptrCache.TryGetValue(flow.RemoteAddress, out var cached))
        {
            if (!string.IsNullOrWhiteSpace(cached))
            {
                flow.Hostname = cached;
                flow.HostnameSource = HostnameSource.ReverseDns;
            }

            return;
        }

        if (_ptrPending.Count >= 32 || !_ptrPending.Add(flow.RemoteAddress))
            return;

        var address = flow.RemoteAddress;
        _ = Task.Run(async () =>
        {
            string? host = null;
            try
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
                var entry = await Dns.GetHostEntryAsync(address, cancel.Token);
                host = string.IsNullOrWhiteSpace(entry.HostName) ? null : entry.HostName;
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
            {
            }

            _enqueue(new PtrItem(address, host));
        });
    }

    private void DropExpired(DateTime now)
    {
        foreach (var flow in _flows.Values.Where(flow => flow.Closed && flow.RecentlyClosedUntil <= now).ToArray())
            _flows.Remove(flow.Key);
    }

    private void Trim()
    {
        if (_flows.Count <= MaxFlows)
            return;

        foreach (var flow in _flows.Values.Where(flow => flow.Closed).OrderBy(flow => flow.EndedAtUtc).ToArray())
        {
            if (_flows.Count <= MaxFlows)
                return;
            _flows.Remove(flow.Key);
        }

        foreach (var flow in _flows.Values.Where(flow => flow.IsListener).OrderBy(flow => flow.LastActivityUtc).ToArray())
        {
            if (_flows.Count <= MaxFlows)
                return;
            _flows.Remove(flow.Key);
        }
    }

    private void TrimAnswers()
    {
        foreach (var list in _answersByIp.Values)
        {
            var remove = list.Count / 2;
            if (remove <= 0)
                continue;
            list.RemoveRange(0, remove);
            _answerCount -= remove;
        }
    }

    private bool Accepts(ProcessImage image) => _follow.Mode switch
    {
        ProcessFollowMode.SingleInstance => image.ProcessId == _follow.ProcessId
            && image.StartTicks != 0
            && image.StartTicks == _follow.ProcessStartTicks,
        ProcessFollowMode.SameExecutable => !string.IsNullOrWhiteSpace(image.Path)
            && string.Equals(image.Path, _follow.ExecutablePath, StringComparison.OrdinalIgnoreCase),
        _ => true
    };

    private LiveFlow Create(FlowKey key, TransportProtocol transport, ProcessImage image, DateTime utc, DataOrigin startOrigin)
    {
        var flow = new LiveFlow
        {
            Key = key,
            Transport = transport,
            ProcessId = image.ProcessId,
            ProcessStartTicks = image.StartTicks,
            ProcessName = image.Name,
            ExecutablePath = image.Path,
            LocalAddress = key.Local,
            LocalPort = key.LocalPort,
            RemoteAddress = key.Remote,
            RemotePort = key.RemotePort,
            StartedAtUtc = startOrigin == DataOrigin.Unavailable ? null : utc,
            StartOrigin = startOrigin,
            LastActivityUtc = utc,
            PortHint = PortHints.Infer(transport, key.RemotePort != 0 ? key.RemotePort : key.LocalPort)
        };
        flow.Scope = NetworkScopeClassifier.Classify(flow.RemoteAddress, _subnets);
        return flow;
    }

    private static void AssignProcess(LiveFlow flow, ProcessImage image)
    {
        if (image.ProcessId == 0)
            return;
        flow.ProcessId = image.ProcessId;
        if (image.StartTicks != 0)
            flow.ProcessStartTicks = image.StartTicks;
        if (!string.IsNullOrWhiteSpace(image.Name))
            flow.ProcessName = image.Name;
        if (!string.IsNullOrWhiteSpace(image.Path))
            flow.ExecutablePath = image.Path;
        flow.FileVersion = image.Version ?? flow.FileVersion;
        if (image.PublisherStatus != PublisherStatus.Unavailable)
        {
            flow.PublisherStatus = image.PublisherStatus;
            flow.Publisher = image.Publisher;
        }
    }

    private ConnectionObservation ToObservation(LiveFlow flow, DateTime now)
    {
        var bytes = ByteAccounting.Project(_etwActive || flow.BytesTracked, flow.LossDuringFlow, flow.BytesSent, flow.BytesReceived);
        if (!_etwActive && !flow.BytesTracked)
            bytes = (null, null, DataOrigin.Unavailable);

        return new ConnectionObservation
        {
            Key = flow.Key.ToString(),
            Transport = flow.Transport,
            ProcessId = flow.ProcessId,
            ProcessStartTicks = flow.ProcessStartTicks,
            ProcessName = flow.ProcessName,
            ExecutablePath = flow.ExecutablePath,
            FileVersion = flow.FileVersion,
            Publisher = flow.Publisher,
            PublisherStatus = flow.PublisherStatus,
            LocalAddress = flow.LocalAddress,
            LocalPort = flow.LocalPort,
            RemoteAddress = flow.RemoteAddress,
            RemotePort = flow.RemotePort,
            Hostname = flow.Hostname,
            HostnameSource = flow.HostnameSource,
            PortHint = flow.PortHint,
            TcpState = flow.Transport == TransportProtocol.Tcp ? flow.TcpState : null,
            Direction = flow.Direction,
            DirectionOrigin = flow.Direction == FlowDirection.Unknown ? DataOrigin.Unavailable : flow.DirectionOrigin,
            BytesSent = bytes.Sent,
            BytesReceived = bytes.Received,
            BytesOrigin = bytes.Origin,
            StartedAtUtc = flow.StartedAtUtc,
            StartOrigin = flow.StartOrigin,
            EndedAtUtc = flow.EndedAtUtc,
            EndOrigin = flow.Closed ? flow.EndOrigin : DataOrigin.Unavailable,
            EndReason = flow.EndReason,
            Scope = flow.Scope,
            IsListener = flow.IsListener,
            RecentlyClosed = flow.Closed && flow.RecentlyClosedUntil > now,
            DomainConfidence = flow.DomainConfidence,
            Domains = flow.Domains
        };
    }

    private static DnsObservation CopyDns(DnsObservation row, DnsItem item, ProcessImage? image, DataOrigin processOrigin, bool completed) =>
        new()
        {
            ObservedAtUtc = row.ObservedAtUtc,
            ProcessId = item.ProcessId > 0 ? item.ProcessId : null,
            ProcessStartTicks = image?.StartTicks ?? row.ProcessStartTicks,
            ProcessName = image?.Name ?? row.ProcessName,
            QueryName = item.QueryName,
            QueryType = item.QueryType,
            QueryTypeName = DnsVocabulary.TypeName(item.QueryType),
            StatusCode = item.StatusCode,
            StatusName = DnsVocabulary.StatusName(item.StatusCode),
            Addresses = item.Addresses,
            Completed = completed,
            ProcessOrigin = processOrigin
        };

    private static bool IsActive(LiveFlow flow, DateTime now)
    {
        if (flow.Closed || flow.IsListener)
            return false;
        if (flow.Transport == TransportProtocol.Udp)
            return now - flow.LastActivityUtc <= TimeSpan.FromSeconds(30);
        return true;
    }

    private static void PushRate(Queue<double> values, double value)
    {
        values.Enqueue(value);
        while (values.Count > 60)
            values.Dequeue();
    }

    private static string GroupKey(string? path, string name) =>
        string.IsNullOrWhiteSpace(path) ? "name:" + name : "path:" + path;

    private static CorrelationConfidence Stronger(CorrelationConfidence left, CorrelationConfidence right) =>
        (CorrelationConfidence)Math.Max((int)left, (int)right);

    private readonly record struct FlowKey(TransportProtocol Transport, string Local, int LocalPort, string Remote, int RemotePort)
    {
        public override string ToString() => $"{Transport}|{Local}|{LocalPort}|{Remote}|{RemotePort}";
    }

    private sealed class LiveFlow
    {
        public FlowKey Key { get; set; }
        public TransportProtocol Transport { get; set; }
        public int ProcessId { get; set; }
        public long ProcessStartTicks { get; set; }
        public string ProcessName { get; set; } = "";
        public string? ExecutablePath { get; set; }
        public string? FileVersion { get; set; }
        public string? Publisher { get; set; }
        public PublisherStatus PublisherStatus { get; set; }
        public string LocalAddress { get; set; } = "";
        public int LocalPort { get; set; }
        public string RemoteAddress { get; set; } = "";
        public int RemotePort { get; set; }
        public string? Hostname { get; set; }
        public HostnameSource HostnameSource { get; set; }
        public string? PortHint { get; set; }
        public string? TcpState { get; set; }
        public FlowDirection Direction { get; set; }
        public DataOrigin DirectionOrigin { get; set; } = DataOrigin.Unavailable;
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
        public bool BytesTracked { get; set; }
        public bool LossDuringFlow { get; set; }
        public DateTime? StartedAtUtc { get; set; }
        public DataOrigin StartOrigin { get; set; }
        public DateTime? EndedAtUtc { get; set; }
        public DataOrigin EndOrigin { get; set; }
        public FlowEndReason EndReason { get; set; }
        public NetworkScope Scope { get; set; }
        public bool IsListener { get; set; }
        public bool Closed { get; set; }
        public DateTime RecentlyClosedUntil { get; set; }
        public DateTime LastActivityUtc { get; set; }
        public int LastPollGeneration { get; set; }
        public int Misses { get; set; }
        public CorrelationConfidence DomainConfidence { get; set; }
        public IReadOnlyList<string> Domains { get; set; } = Array.Empty<string>();
    }

    private sealed class ClosedApp
    {
        public string GroupKey { get; set; } = "";
        public string Name { get; set; } = "";
        public string? ExecutablePath { get; set; }
        public string? FileVersion { get; set; }
        public string? Publisher { get; set; }
        public PublisherStatus PublisherStatus { get; set; }
        public long Sent { get; set; }
        public long Received { get; set; }
        public bool Tracked { get; set; }
        public bool Approximate { get; set; }
        public HashSet<string> Addresses { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, CorrelationConfidence> Domains { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class AppBuilder
    {
        public string GroupKey { get; set; } = "";
        public string Name { get; set; } = "";
        public string? ExecutablePath { get; set; }
        public string? FileVersion { get; set; }
        public string? Publisher { get; set; }
        public PublisherStatus PublisherStatus { get; set; }
        public long Sent { get; set; }
        public long Received { get; set; }
        public bool Tracked { get; set; }
        public bool Approximate { get; set; }
        public int Active { get; set; }
        public HashSet<string> Addresses { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, CorrelationConfidence> Domains { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static AppBuilder FromClosed(ClosedApp closed)
        {
            var builder = new AppBuilder
            {
                GroupKey = closed.GroupKey,
                Name = closed.Name,
                ExecutablePath = closed.ExecutablePath,
                FileVersion = closed.FileVersion,
                Publisher = closed.Publisher,
                PublisherStatus = closed.PublisherStatus,
                Sent = closed.Sent,
                Received = closed.Received,
                Tracked = closed.Tracked,
                Approximate = closed.Approximate
            };
            foreach (var address in closed.Addresses)
                builder.Addresses.Add(address);
            foreach (var domain in closed.Domains)
                builder.Domains[domain.Key] = domain.Value;
            return builder;
        }

        public void Absorb(LiveFlow flow, DateTime now)
        {
            if (!string.IsNullOrWhiteSpace(flow.ProcessName))
                Name = flow.ProcessName;
            ExecutablePath ??= flow.ExecutablePath;
            FileVersion ??= flow.FileVersion;
            if (flow.PublisherStatus != PublisherStatus.Unavailable)
            {
                PublisherStatus = flow.PublisherStatus;
                Publisher = flow.Publisher;
            }

            if (!flow.Closed && IsActive(flow, now))
                Active++;
            if (flow.Closed)
                return;

            if (flow.BytesTracked)
            {
                Tracked = true;
                Sent += flow.BytesSent;
                Received += flow.BytesReceived;
                if (flow.LossDuringFlow)
                    Approximate = true;
            }

            if (!IpFormatting.IsUnspecified(flow.RemoteAddress))
                Addresses.Add(flow.RemoteAddress);
            foreach (var domain in flow.Domains)
                Domains[domain] = Stronger(Domains.GetValueOrDefault(domain), flow.DomainConfidence);
        }

        public ApplicationObservation Build()
        {
            var origin = !Tracked
                ? DataOrigin.Unavailable
                : Approximate ? DataOrigin.Approximate : DataOrigin.Observed;
            return new ApplicationObservation
            {
                GroupKey = GroupKey,
                Name = string.IsNullOrWhiteSpace(Name) ? "Unknown" : Name,
                ExecutablePath = ExecutablePath,
                FileVersion = FileVersion,
                Publisher = Publisher,
                PublisherStatus = PublisherStatus,
                BytesSent = origin == DataOrigin.Unavailable ? null : Sent,
                BytesReceived = origin == DataOrigin.Unavailable ? null : Received,
                BytesOrigin = origin,
                ActiveFlows = Active,
                RemoteAddresses = Addresses.OrderBy(address => address).ToArray(),
                Domains = Domains
                    .Where(pair => pair.Value != CorrelationConfidence.None)
                    .Select(pair => new DomainAttribution { Name = pair.Key, Confidence = pair.Value })
                    .OrderBy(domain => domain.Name)
                    .ToArray()
            };
        }
    }
}
