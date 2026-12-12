namespace Vortex.Core;

public static class PortHints
{
    public static string? Infer(TransportProtocol transport, int port) => (transport, port) switch
    {
        (TransportProtocol.Udp, 443) => "HTTPS/QUIC",
        (_, 20) or (_, 21) => "FTP",
        (_, 22) => "SSH",
        (_, 23) => "Telnet",
        (_, 25) => "SMTP",
        (_, 53) => "DNS",
        (_, 80) => "HTTP",
        (_, 110) => "POP3",
        (_, 123) => "NTP",
        (_, 143) => "IMAP",
        (_, 443) => "HTTPS",
        (_, 445) => "SMB",
        (_, 465) => "SMTPS",
        (_, 587) => "SMTP",
        (_, 993) => "IMAPS",
        (_, 995) => "POP3S",
        (_, 1433) => "MSSQL",
        (_, 3306) => "MySQL",
        (_, 3389) => "RDP",
        (_, 5353) => "mDNS",
        (_, 8080) => "HTTP",
        (_, 8443) => "HTTPS",
        _ => null
    };
}
