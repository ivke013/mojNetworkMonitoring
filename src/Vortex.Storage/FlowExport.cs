using System.Globalization;
using System.Text.Json;
using Vortex.Core;

namespace Vortex.Storage;

public static class FlowExport
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static void WriteCsv(TextWriter writer, IEnumerable<ConnectionObservation> flows)
    {
        writer.WriteLine(string.Join(",",
            "Proces", "PID", "Putanja", "LokalnaAdresa", "LokalniPort", "UdaljenaAdresa", "UdaljeniPort",
            "ImeHosta", "Protokol", "Natuknica", "Stanje", "Smer", "Poslato", "Primljeno",
            "PorekloBajtova", "PocetakUtc", "PorekloPocetka", "KrajUtc", "PorekloKraja", "RazlogKraja",
            "Mreza", "Domeni", "PouzdanostDomena"));

        foreach (var flow in flows)
        {
            writer.WriteLine(string.Join(",",
                CsvFormat.Field(flow.ProcessName),
                flow.ProcessId.ToString(CultureInfo.InvariantCulture),
                CsvFormat.Field(flow.ExecutablePath),
                CsvFormat.Field(flow.LocalAddress),
                flow.LocalPort.ToString(CultureInfo.InvariantCulture),
                CsvFormat.Field(flow.RemoteAddress),
                flow.RemotePort.ToString(CultureInfo.InvariantCulture),
                CsvFormat.Field(flow.HostnameText),
                flow.ProtocolName,
                CsvFormat.Field(flow.PortHint),
                CsvFormat.Field(flow.StateText),
                CsvFormat.Field(flow.DirectionName),
                flow.BytesSent?.ToString(CultureInfo.InvariantCulture) ?? "",
                flow.BytesReceived?.ToString(CultureInfo.InvariantCulture) ?? "",
                CsvFormat.Field(flow.BytesOriginText),
                Format(flow.StartedAtUtc),
                CsvFormat.Field(ConnectionObservation.DescribeOrigin(flow.StartOrigin)),
                Format(flow.EndedAtUtc),
                CsvFormat.Field(ConnectionObservation.DescribeOrigin(flow.EndOrigin)),
                CsvFormat.Field(flow.EndReasonText),
                CsvFormat.Field(flow.ScopeName),
                CsvFormat.Field(string.Join("; ", flow.Domains)),
                CsvFormat.Field(ConfidenceText(flow.DomainConfidence))));
        }
    }

    public static void WriteJson(Stream stream, IEnumerable<ConnectionObservation> flows)
    {
        var rows = flows.Select(flow => new
        {
            Proces = flow.ProcessName,
            PID = flow.ProcessId,
            Putanja = flow.ExecutablePath,
            Verzija = flow.FileVersion,
            Izdavac = flow.PublisherText,
            LokalnaAdresa = flow.LocalAddress,
            LokalniPort = flow.LocalPort,
            UdaljenaAdresa = flow.RemoteAddress,
            UdaljeniPort = flow.RemotePort,
            ImeHosta = flow.HostnameText,
            Protokol = flow.ProtocolName,
            Natuknica = flow.PortHint,
            Stanje = flow.StateText,
            Smer = flow.DirectionName,
            Poslato = flow.BytesSent,
            Primljeno = flow.BytesReceived,
            PorekloBajtova = flow.BytesOriginText,
            PocetakUtc = flow.StartedAtUtc,
            PorekloPocetka = ConnectionObservation.DescribeOrigin(flow.StartOrigin),
            KrajUtc = flow.EndedAtUtc,
            PorekloKraja = ConnectionObservation.DescribeOrigin(flow.EndOrigin),
            RazlogKraja = flow.EndReasonText,
            Mreza = flow.ScopeName,
            Domeni = flow.Domains,
            PouzdanostDomena = ConfidenceText(flow.DomainConfidence)
        });
        JsonSerializer.Serialize(stream, rows, JsonOptions);
    }

    private static string ConfidenceText(CorrelationConfidence confidence) => confidence switch
    {
        CorrelationConfidence.High => "Visoka",
        CorrelationConfidence.Low => "Niska",
        CorrelationConfidence.Ambiguous => "Nejasna",
        _ => "Nema"
    };

    private static string Format(DateTime? utc) =>
        utc?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) ?? "";
}
