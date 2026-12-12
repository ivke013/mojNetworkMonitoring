namespace Vortex.Core;

public static class ByteAccounting
{
    public static (long? Sent, long? Received, DataOrigin Origin) Project(
        bool byteSourceActive,
        bool lossDuringFlow,
        long sent,
        long received)
    {
        if (!byteSourceActive)
            return (null, null, DataOrigin.Unavailable);

        if (lossDuringFlow)
            return (sent, received, DataOrigin.Approximate);

        return (sent, received, DataOrigin.Observed);
    }
}
