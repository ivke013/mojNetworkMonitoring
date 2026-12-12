using Vortex.Monitoring;

namespace Vortex.Core.Tests;

public class EndpointTableTests
{
    [Fact]
    public void TcpAndUdpTablesCanBeRead()
    {
        var rows = new List<TableEndpoint>();
        var ok = EndpointTableReader.TryRead(rows);

        Assert.True(ok);
        Assert.Contains(rows, row => row.LocalPort > 0);
        Assert.All(rows, row => Assert.False(string.IsNullOrWhiteSpace(row.LocalAddress)));
    }
}
