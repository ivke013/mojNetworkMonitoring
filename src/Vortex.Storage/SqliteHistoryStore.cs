using System.Globalization;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Vortex.Core;

namespace Vortex.Storage;

public sealed class SqliteHistoryStore : IHistoryStore
{
    private readonly string _path;
    private readonly Channel<WorkItem> _channel = Channel.CreateUnbounded<WorkItem>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });
    private readonly Task _writer;
    private int _retentionDays = 30;
    private int _correlationWindowSeconds = 120;
    private bool _reverseDns = true;
    private bool _ready;

    public SqliteHistoryStore(string? databasePath = null)
    {
        _path = databasePath ?? AppPaths.DatabasePath;
        _writer = Task.Run(WriteLoop);
    }

    public int RetentionDays => _retentionDays;
    public int CorrelationWindowSeconds => _correlationWindowSeconds;
    public bool ReverseDnsEnabled => _reverseDns;

    public void Initialize()
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            CREATE TABLE IF NOT EXISTS setting (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS flow (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                ended_at TEXT NOT NULL,
                started_at TEXT NULL,
                start_origin TEXT NOT NULL,
                end_origin TEXT NOT NULL,
                end_reason TEXT NOT NULL,
                transport TEXT NOT NULL,
                process_name TEXT NOT NULL,
                process_id INTEGER NOT NULL,
                process_start_ticks INTEGER NOT NULL,
                executable_path TEXT NULL,
                file_version TEXT NULL,
                publisher TEXT NULL,
                publisher_status TEXT NOT NULL,
                local_address TEXT NOT NULL,
                local_port INTEGER NOT NULL,
                remote_address TEXT NOT NULL,
                remote_port INTEGER NOT NULL,
                hostname TEXT NULL,
                hostname_source TEXT NOT NULL,
                port_hint TEXT NULL,
                tcp_state TEXT NULL,
                direction TEXT NOT NULL,
                direction_origin TEXT NOT NULL,
                bytes_sent INTEGER NULL,
                bytes_received INTEGER NULL,
                bytes_origin TEXT NOT NULL,
                scope TEXT NOT NULL,
                domain_confidence TEXT NOT NULL,
                domains TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_flow_ended ON flow(ended_at);
            CREATE INDEX IF NOT EXISTS ix_flow_process ON flow(process_name);
            CREATE INDEX IF NOT EXISTS ix_flow_remote ON flow(remote_address);
            CREATE INDEX IF NOT EXISTS ix_flow_path ON flow(executable_path);
            CREATE TABLE IF NOT EXISTS dns_query (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                observed_at TEXT NOT NULL,
                process_id INTEGER NULL,
                process_start_ticks INTEGER NOT NULL,
                process_name TEXT NULL,
                process_origin TEXT NOT NULL,
                query_name TEXT NOT NULL,
                query_type INTEGER NOT NULL,
                query_type_name TEXT NOT NULL,
                status_code INTEGER NULL,
                status_name TEXT NOT NULL,
                addresses TEXT NOT NULL,
                completed INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_dns_name ON dns_query(query_name);
            CREATE INDEX IF NOT EXISTS ix_dns_time ON dns_query(observed_at);
            """;
        command.ExecuteNonQuery();
        _retentionDays = ReadInt(connection, "retention_days", 30);
        _correlationWindowSeconds = ReadInt(connection, "correlation_window_seconds", 120);
        _reverseDns = ReadInt(connection, "reverse_dns", 1) != 0;
        _ready = true;
    }

    public void AppendClosedFlow(ConnectionObservation flow)
    {
        if (!_ready || flow.IsListener)
            return;
        _channel.Writer.TryWrite(new FlowWork(flow));
    }

    public void AppendDns(DnsObservation query)
    {
        if (!_ready || !query.Completed)
            return;
        _channel.Writer.TryWrite(new DnsWork(query));
    }

    public void SaveSettings(int retentionDays, int correlationWindowSeconds, bool reverseDnsEnabled)
    {
        _retentionDays = retentionDays;
        _correlationWindowSeconds = Math.Clamp(correlationWindowSeconds, 5, 600);
        _reverseDns = reverseDnsEnabled;
        if (!_ready)
            return;

        using var connection = Open();
        WriteSetting(connection, "retention_days", _retentionDays.ToString(CultureInfo.InvariantCulture));
        WriteSetting(connection, "correlation_window_seconds", _correlationWindowSeconds.ToString(CultureInfo.InvariantCulture));
        WriteSetting(connection, "reverse_dns", _reverseDns ? "1" : "0");
    }

    public void PurgeExpired()
    {
        if (!_ready || _retentionDays <= 0)
            return;

        var cutoff = DateTime.UtcNow.AddDays(-_retentionDays).ToString("o", CultureInfo.InvariantCulture);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM flow WHERE ended_at < $cutoff; DELETE FROM dns_query WHERE observed_at < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", cutoff);
        command.ExecuteNonQuery();
    }

    public void ClearAll()
    {
        if (!_ready)
            return;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM flow; DELETE FROM dns_query;";
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<ConnectionObservation> SearchFlows(HistoryQuery query)
    {
        if (!_ready)
            return Array.Empty<ConnectionObservation>();

        using var connection = Open();
        using var command = connection.CreateCommand();
        var like = string.IsNullOrWhiteSpace(query.Text) ? null : "%" + EscapeLike(query.Text.Trim()) + "%";
        command.CommandText = """
            SELECT ended_at, started_at, start_origin, end_origin, end_reason, transport, process_name, process_id,
                   process_start_ticks, executable_path, file_version, publisher, publisher_status, local_address,
                   local_port, remote_address, remote_port, hostname, hostname_source, port_hint, tcp_state,
                   direction, direction_origin, bytes_sent, bytes_received, bytes_origin, scope, domain_confidence, domains
            FROM flow
            WHERE ($text IS NULL OR process_name LIKE $text ESCAPE '\' OR remote_address LIKE $text ESCAPE '\'
                   OR domains LIKE $text ESCAPE '\' OR IFNULL(executable_path, '') LIKE $text ESCAPE '\'
                   OR IFNULL(hostname, '') LIKE $text ESCAPE '\')
              AND ($path IS NULL OR executable_path = $path)
              AND ($from IS NULL OR ended_at >= $from)
              AND ($to IS NULL OR ended_at <= $to)
            ORDER BY ended_at DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$text", (object?)like ?? DBNull.Value);
        command.Parameters.AddWithValue("$path", (object?)query.ExecutablePath ?? DBNull.Value);
        command.Parameters.AddWithValue("$from", query.FromUtc?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$to", query.ToUtc?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 100_000));

        var rows = new List<ConnectionObservation>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            rows.Add(ReadFlow(reader));
        return rows;
    }

    public void ExportFlows(string path, HistoryQuery query, bool json)
    {
        var flows = SearchFlows(query with { Limit = Math.Max(query.Limit, 100_000) });
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        if (json)
        {
            using var stream = File.Create(path);
            FlowExport.WriteJson(stream, flows);
            return;
        }

        using var writer = new StreamWriter(path);
        FlowExport.WriteCsv(writer, flows);
    }

    public void Flush()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_channel.Writer.TryWrite(new FlushWork(done)))
            return;
        done.Task.Wait(TimeSpan.FromSeconds(3));
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        try
        {
            await _writer.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (TimeoutException)
        {
        }
    }

    private async Task WriteLoop()
    {
        var batch = new List<WorkItem>(128);
        while (await _channel.Reader.WaitToReadAsync())
        {
            batch.Clear();
            while (batch.Count < 100 && _channel.Reader.TryRead(out var item))
                batch.Add(item);
            if (batch.Count == 0 || !_ready)
                continue;

            try
            {
                using var connection = Open();
                using var transaction = connection.BeginTransaction();
                var flushes = new List<FlushWork>();
                foreach (var item in batch)
                {
                    switch (item)
                    {
                        case FlowWork flow:
                            InsertFlow(connection, transaction, flow.Flow);
                            break;
                        case DnsWork dns:
                            InsertDns(connection, transaction, dns.Query);
                            break;
                        case FlushWork flush:
                            flushes.Add(flush);
                            break;
                    }
                }

                transaction.Commit();
                foreach (var flush in flushes)
                    flush.Done.TrySetResult();
            }
            catch (SqliteException)
            {
            }
        }
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_path}");
        connection.Open();
        return connection;
    }

    private static void InsertFlow(SqliteConnection connection, SqliteTransaction transaction, ConnectionObservation flow)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO flow (
                ended_at, started_at, start_origin, end_origin, end_reason, transport, process_name, process_id,
                process_start_ticks, executable_path, file_version, publisher, publisher_status, local_address,
                local_port, remote_address, remote_port, hostname, hostname_source, port_hint, tcp_state, direction,
                direction_origin, bytes_sent, bytes_received, bytes_origin, scope, domain_confidence, domains)
            VALUES (
                $ended, $started, $startOrigin, $endOrigin, $endReason, $transport, $process, $pid, $startTicks,
                $path, $version, $publisher, $publisherStatus, $local, $localPort, $remote, $remotePort, $host,
                $hostSource, $hint, $state, $direction, $directionOrigin, $sent, $received, $bytesOrigin, $scope,
                $confidence, $domains);
            """;
        command.Parameters.AddWithValue("$ended", (flow.EndedAtUtc ?? DateTime.UtcNow).ToString("o", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$started", flow.StartedAtUtc?.ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$startOrigin", flow.StartOrigin.ToString());
        command.Parameters.AddWithValue("$endOrigin", flow.EndOrigin.ToString());
        command.Parameters.AddWithValue("$endReason", flow.EndReason.ToString());
        command.Parameters.AddWithValue("$transport", flow.ProtocolName);
        command.Parameters.AddWithValue("$process", flow.ProcessName);
        command.Parameters.AddWithValue("$pid", flow.ProcessId);
        command.Parameters.AddWithValue("$startTicks", flow.ProcessStartTicks);
        command.Parameters.AddWithValue("$path", (object?)flow.ExecutablePath ?? DBNull.Value);
        command.Parameters.AddWithValue("$version", (object?)flow.FileVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$publisher", (object?)flow.Publisher ?? DBNull.Value);
        command.Parameters.AddWithValue("$publisherStatus", flow.PublisherStatus.ToString());
        command.Parameters.AddWithValue("$local", flow.LocalAddress);
        command.Parameters.AddWithValue("$localPort", flow.LocalPort);
        command.Parameters.AddWithValue("$remote", flow.RemoteAddress);
        command.Parameters.AddWithValue("$remotePort", flow.RemotePort);
        command.Parameters.AddWithValue("$host", (object?)flow.Hostname ?? DBNull.Value);
        command.Parameters.AddWithValue("$hostSource", flow.HostnameSource.ToString());
        command.Parameters.AddWithValue("$hint", (object?)flow.PortHint ?? DBNull.Value);
        command.Parameters.AddWithValue("$state", (object?)flow.TcpState ?? DBNull.Value);
        command.Parameters.AddWithValue("$direction", flow.Direction.ToString());
        command.Parameters.AddWithValue("$directionOrigin", flow.DirectionOrigin.ToString());
        command.Parameters.AddWithValue("$sent", flow.BytesSent.HasValue ? flow.BytesSent.Value : DBNull.Value);
        command.Parameters.AddWithValue("$received", flow.BytesReceived.HasValue ? flow.BytesReceived.Value : DBNull.Value);
        command.Parameters.AddWithValue("$bytesOrigin", flow.BytesOrigin.ToString());
        command.Parameters.AddWithValue("$scope", flow.Scope.ToString());
        command.Parameters.AddWithValue("$confidence", flow.DomainConfidence.ToString());
        command.Parameters.AddWithValue("$domains", string.Join("; ", flow.Domains));
        command.ExecuteNonQuery();
    }

    private static void InsertDns(SqliteConnection connection, SqliteTransaction transaction, DnsObservation query)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO dns_query (
                observed_at, process_id, process_start_ticks, process_name, process_origin, query_name, query_type,
                query_type_name, status_code, status_name, addresses, completed)
            VALUES ($at, $pid, $ticks, $name, $origin, $query, $type, $typeName, $status, $statusName, $addresses, 1);
            """;
        command.Parameters.AddWithValue("$at", query.ObservedAtUtc.ToString("o", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$pid", query.ProcessId.HasValue ? query.ProcessId.Value : DBNull.Value);
        command.Parameters.AddWithValue("$ticks", query.ProcessStartTicks);
        command.Parameters.AddWithValue("$name", (object?)query.ProcessName ?? DBNull.Value);
        command.Parameters.AddWithValue("$origin", query.ProcessOrigin.ToString());
        command.Parameters.AddWithValue("$query", query.QueryName);
        command.Parameters.AddWithValue("$type", query.QueryType);
        command.Parameters.AddWithValue("$typeName", query.QueryTypeName);
        command.Parameters.AddWithValue("$status", query.StatusCode.HasValue ? query.StatusCode.Value : DBNull.Value);
        command.Parameters.AddWithValue("$statusName", query.StatusName);
        command.Parameters.AddWithValue("$addresses", string.Join("; ", query.Addresses));
        command.ExecuteNonQuery();
    }

    private static ConnectionObservation ReadFlow(SqliteDataReader reader)
    {
        var domains = reader.GetString(28);
        return new ConnectionObservation
        {
            Key = "history:" + reader.GetString(0) + ":" + reader.GetInt32(7) + ":" + reader.GetString(15),
            EndedAtUtc = ParseTime(reader.GetString(0)),
            StartedAtUtc = reader.IsDBNull(1) ? null : ParseTime(reader.GetString(1)),
            StartOrigin = Enum.Parse<DataOrigin>(reader.GetString(2)),
            EndOrigin = Enum.Parse<DataOrigin>(reader.GetString(3)),
            EndReason = Enum.Parse<FlowEndReason>(reader.GetString(4)),
            Transport = reader.GetString(5) == "UDP" ? TransportProtocol.Udp : TransportProtocol.Tcp,
            ProcessName = reader.GetString(6),
            ProcessId = reader.GetInt32(7),
            ProcessStartTicks = reader.GetInt64(8),
            ExecutablePath = reader.IsDBNull(9) ? null : reader.GetString(9),
            FileVersion = reader.IsDBNull(10) ? null : reader.GetString(10),
            Publisher = reader.IsDBNull(11) ? null : reader.GetString(11),
            PublisherStatus = Enum.Parse<PublisherStatus>(reader.GetString(12)),
            LocalAddress = reader.GetString(13),
            LocalPort = reader.GetInt32(14),
            RemoteAddress = reader.GetString(15),
            RemotePort = reader.GetInt32(16),
            Hostname = reader.IsDBNull(17) ? null : reader.GetString(17),
            HostnameSource = Enum.Parse<HostnameSource>(reader.GetString(18)),
            PortHint = reader.IsDBNull(19) ? null : reader.GetString(19),
            TcpState = reader.IsDBNull(20) ? null : reader.GetString(20),
            Direction = Enum.Parse<FlowDirection>(reader.GetString(21)),
            DirectionOrigin = Enum.Parse<DataOrigin>(reader.GetString(22)),
            BytesSent = reader.IsDBNull(23) ? null : reader.GetInt64(23),
            BytesReceived = reader.IsDBNull(24) ? null : reader.GetInt64(24),
            BytesOrigin = Enum.Parse<DataOrigin>(reader.GetString(25)),
            Scope = Enum.Parse<NetworkScope>(reader.GetString(26)),
            DomainConfidence = Enum.Parse<CorrelationConfidence>(reader.GetString(27)),
            Domains = string.IsNullOrWhiteSpace(domains)
                ? Array.Empty<string>()
                : domains.Split("; ", StringSplitOptions.RemoveEmptyEntries)
        };
    }

    private static int ReadInt(SqliteConnection connection, string key, int fallback)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM setting WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        var value = command.ExecuteScalar() as string;
        return int.TryParse(value, out var parsed) ? parsed : fallback;
    }

    private static void WriteSetting(SqliteConnection connection, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO setting(key, value) VALUES ($key, $value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static DateTime ParseTime(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();

    private static string EscapeLike(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private abstract record WorkItem;
    private sealed record FlowWork(ConnectionObservation Flow) : WorkItem;
    private sealed record DnsWork(DnsObservation Query) : WorkItem;
    private sealed record FlushWork(TaskCompletionSource Done) : WorkItem;
}
