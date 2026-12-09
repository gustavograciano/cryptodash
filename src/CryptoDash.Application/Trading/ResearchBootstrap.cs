namespace CryptoDash.Application.Trading;

public static class ResearchBootstrapEngine
{
    public sealed class XorShift32(uint seed)
    {
        private uint state = seed == 0 ? 2463534242u : seed;
        public uint Next() { var x = state; x ^= x << 13; x ^= x >> 17; x ^= x << 5; return state = x; }
        // Rejection sampling avoids modulo bias when selecting a block's start.
        public int Index(int length)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
            var n = (uint)length; var threshold = unchecked(0u - n) % n; uint x;
            do { x = Next(); } while (x < threshold);
            return (int)(x % n);
        }
    }
    public static decimal Percentile(IReadOnlyList<decimal> sorted, decimal probability)
    {
        if (sorted.Count == 0 || probability < 0 || probability > 1) throw new ArgumentOutOfRangeException(nameof(probability));
        return sorted[Math.Clamp((int)decimal.Ceiling(probability * sorted.Count) - 1, 0, sorted.Count - 1)];
    }
    public static ResearchBootstrap Run(IReadOnlyList<decimal> returns, int block, int paths = 5000, uint seed = 20261207, CancellationToken ct = default)
    {
        if (block < 1 || paths is < 1 or > 100000 || returns.Any(r => r <= -1)) throw new TradingValidationException("Configuração/retornos do bootstrap inválidos.");
        if (returns.Count < 100)
            return new(block, paths, seed, returns.Count, "Inconclusive", null, null, null, null, null, Array.Empty<ResearchHistogram>());
        var random = new XorShift32(seed); var terminal = new decimal[paths]; var drawdowns = new decimal[paths]; var losses = 0;
        for (var path = 0; path < paths; path++)
        {
            if (path % 64 == 0) ct.ThrowIfCancellationRequested();
            double equity = 1, peak = 1, dd = 0; var used = 0;
            while (used < returns.Count)
            {
                var start = random.Index(returns.Count);
                for (var i = 0; i < block && used < returns.Count; i++, used++)
                {
                    equity *= 1 + (double)returns[(start + i) % returns.Count];
                    peak = Math.Max(peak, equity); dd = Math.Max(dd, (peak - equity) / peak);
                }
            }
            terminal[path] = Round((equity - 1) * 100); drawdowns[path] = Round(dd * 100);
            if (equity < 1) losses++;
        }
        Array.Sort(terminal); Array.Sort(drawdowns);
        var max = Math.Max(1m, drawdowns[^1]); var width = max / 20;
        var bins = Enumerable.Range(0, 20).Select(i => new ResearchHistogram(Round((double)(i * width)), Round((double)((i + 1) * width)),
            drawdowns.Count(d => d >= i * width && (i == 19 ? d <= max : d < (i + 1) * width)))).ToList();
        return new(block, paths, seed, returns.Count, "Completed", Percentile(terminal, .05m), Percentile(terminal, .5m),
            Percentile(terminal, .95m), Percentile(drawdowns, .95m), decimal.Round(100m * losses / paths, 8), bins);
    }
    private static decimal Round(double value) => decimal.Round((decimal)value, 8, MidpointRounding.ToEven);
}
