using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

// Corrects only the paper clock, never the operating system or JWT clock. Samples expire
// on monotonic elapsed time; RTT uncertainty and implausible offsets fail closed.
public sealed class PaperMarketClock(TimeProvider host) : TimeProvider, IPaperClockCalibration
{
    private sealed record Sample(double Offset, long MonotonicTimestamp);
    private volatile Sample? sample;
    public DateTimeOffset HostUtcNow => host.GetUtcNow();
    public bool IsSynchronized => sample is { } s && host.GetElapsedTime(s.MonotonicTimestamp) <= TimeSpan.FromMinutes(5);
    public double OffsetMilliseconds => sample?.Offset ?? 0;
    public override DateTimeOffset GetUtcNow() => HostUtcNow.AddMilliseconds(OffsetMilliseconds);
    public override long GetTimestamp() => host.GetTimestamp();
    public override long TimestampFrequency => host.TimestampFrequency;
    public void Synchronize(long serverTime, DateTimeOffset sentHostUtc, DateTimeOffset receivedHostUtc, TimeSpan roundTrip)
    {
        if (roundTrip < TimeSpan.Zero || roundTrip > TimeSpan.FromSeconds(5) || receivedHostUtc < sentHostUtc ||
            Math.Abs((receivedHostUtc - sentHostUtc - roundTrip).TotalMilliseconds) > 1000)
            throw new IOException("Amostra de horário com RTT ou salto de relógio inválido.");
        var midpoint = sentHostUtc.ToUnixTimeMilliseconds() + (receivedHostUtc - sentHostUtc).TotalMilliseconds / 2;
        var offset = serverTime - midpoint;
        if (Math.Abs(offset) > TimeSpan.FromMinutes(2).TotalMilliseconds)
            throw new TradingValidationException("Desvio do relógio excede dois minutos; verifique o horário do host antes de retomar.");
        sample = new(offset, host.GetTimestamp());
    }
}
