namespace Vortex.Core;

public sealed class DnsAnswer
{
    public required string QueryName { get; init; }
    public required int ProcessId { get; init; }
    public required long ProcessStartTicks { get; init; }
    public required DateTime ObservedAtUtc { get; init; }
    public required int QueryType { get; init; }
    public required bool Success { get; init; }
    public required IReadOnlyList<string> Addresses { get; init; }
}

public readonly record struct CorrelationMatch(CorrelationConfidence Confidence, IReadOnlyList<string> Domains);

public static class DnsCorrelator
{
    public static CorrelationMatch Correlate(
        int processId,
        long processStartTicks,
        string remoteAddress,
        DateTime? flowStartedAtUtc,
        bool flowStartObserved,
        TimeSpan window,
        IReadOnlyList<DnsAnswer> answers)
    {
        if (processStartTicks == 0 || IpFormatting.IsUnspecified(remoteAddress))
            return new CorrelationMatch(CorrelationConfidence.None, Array.Empty<string>());

        var candidates = answers.Where(answer =>
                answer.Success
                && DnsVocabulary.IsAddressQuery(answer.QueryType)
                && answer.ProcessId == processId
                && answer.ProcessStartTicks == processStartTicks
                && answer.Addresses.Contains(remoteAddress, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0)
            return new CorrelationMatch(CorrelationConfidence.None, Array.Empty<string>());

        if (!flowStartObserved || flowStartedAtUtc is null)
        {
            return new CorrelationMatch(
                CorrelationConfidence.Low,
                candidates.Select(answer => answer.QueryName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }

        var start = flowStartedAtUtc.Value;
        var reliable = candidates.Where(answer =>
                answer.ObservedAtUtc <= start.AddSeconds(2)
                && answer.ObservedAtUtc >= start - window)
            .Select(answer => answer.QueryName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (reliable.Length == 1)
            return new CorrelationMatch(CorrelationConfidence.High, reliable);

        if (reliable.Length > 1)
            return new CorrelationMatch(CorrelationConfidence.Ambiguous, reliable);

        var weaker = candidates
            .Where(answer => Math.Abs((answer.ObservedAtUtc - start).TotalSeconds) <= window.TotalSeconds)
            .Select(answer => answer.QueryName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (weaker.Length > 0)
            return new CorrelationMatch(CorrelationConfidence.Low, weaker);

        return new CorrelationMatch(CorrelationConfidence.None, Array.Empty<string>());
    }
}
