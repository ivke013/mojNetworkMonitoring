namespace Vortex.Core;

public static class DnsVocabulary
{
    public static string TypeName(int queryType) => queryType switch
    {
        1 => "A",
        2 => "NS",
        5 => "CNAME",
        6 => "SOA",
        12 => "PTR",
        15 => "MX",
        16 => "TXT",
        28 => "AAAA",
        33 => "SRV",
        65 => "HTTPS",
        255 => "ANY",
        _ => $"TIP {queryType}"
    };

    public static string StatusName(int? status) => status switch
    {
        null => "U toku",
        0 => "Uspešno",
        9003 => "Ime ne postoji",
        9501 => "Nema zapisa",
        1460 => "Isteklo vreme",
        _ => status.Value.ToString()
    };

    public static bool IsAddressQuery(int queryType) => queryType is 1 or 28;
}
