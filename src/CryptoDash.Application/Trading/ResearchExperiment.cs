namespace CryptoDash.Application.Trading;

public static class ResearchExperiment
{
    public const string Version = "research-v1.1";
    public const uint Seed = 20261207;
    public static IReadOnlyList<(DateTimeOffset TrainFrom, DateTimeOffset TestFrom, DateTimeOffset TestUntil, bool Holdout)> Schedule()
        => Enumerable.Range(0, 12).Select(i =>
        {
            var test = new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(i * 3);
            return (test.AddMonths(-12), test, test.AddMonths(3), i == 11);
        }).ToList();
    public static IReadOnlyList<TradingParameters> Grid(string strategy)
    {
        var rows = new List<TradingParameters>();
        if (strategy == "trend-sma-v1") foreach (var fast in new[] { 3, 5, 8 }) foreach (var slow in new[] { 15, 20, 30 })
            rows.Add(new() { FastPeriod = fast, SlowPeriod = slow });
        else if (strategy == "mean-reversion-v1") foreach (var slow in new[] { 15, 20, 30 }) foreach (var band in new[] { .005m, .01m, .02m })
            rows.Add(new() { SlowPeriod = slow, MeanReversionBand = band });
        else throw new TradingValidationException("Regra de pesquisa desconhecida.");
        return rows;
    }
    public static TradingParameters Perturb(string strategy, TradingParameters p, decimal a, decimal b)
    {
        if (strategy == "trend-sma-v1")
        {
            var slow = Math.Clamp((int)decimal.Round(p.SlowPeriod * b, 0, MidpointRounding.AwayFromZero), 3, 200);
            return p with { SlowPeriod = slow, FastPeriod = Math.Clamp((int)decimal.Round(p.FastPeriod * a, 0, MidpointRounding.AwayFromZero), 2, Math.Min(100, slow - 1)) };
        }
        return p with { SlowPeriod = Math.Clamp((int)decimal.Round(p.SlowPeriod * a, 0, MidpointRounding.AwayFromZero), 6, 200), MeanReversionBand = TradingEngine.Money(p.MeanReversionBand * b) };
    }
    public static (TradingParameters Parameters, IReadOnlyList<ResearchCandidate> Candidates, bool Sufficient) Select(
        IReadOnlyList<Candle> candles, int from, int through, string strategy, CancellationToken ct = default)
    {
        var candidates = Grid(strategy).Select((p, i) =>
        {
            ct.ThrowIfCancellationRequested();
            var run = ResearchReplay.Run(candles, from, through, strategy, p, ct: ct);
            return new ResearchCandidate(i, p, run.Metrics, TradingEngine.Money(run.Metrics.ReturnPct - .5m * run.Metrics.MaxDrawdownPct), run.Metrics.ClosedTrades >= 20);
        }).ToList();
        var eligible = candidates.Where(c => c.Eligible).OrderByDescending(c => c.Score).ThenBy(c => c.Index).FirstOrDefault();
        return (eligible?.Parameters ?? new TradingParameters(), candidates, eligible is not null);
    }
    public static ResearchReport Run(IReadOnlyList<Candle> candles, ResearchDatasetInfo dataset, string protocolHash,
        DateTimeOffset generatedAt, Action<string>? progress = null, CancellationToken ct = default)
    {
        if (candles.Count != dataset.Count || candles[0].OpenTime != new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() ||
            candles[^1].CloseTime != new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - 1)
            throw new TradingValidationException("O protocolo exige o período completo pré-registrado, sem substituição silenciosa de dados.");
        var results = new List<ResearchStrategy>();
        foreach (var strategy in new[] { "trend-sma-v1", "mean-reversion-v1" })
        {
            var folds = new List<ResearchFold>(); var curve = new List<ResearchPoint>(); var trades = new List<ResearchTrade>();
            var cash = 10000m; var highWater = cash; var fees = 0m; ResearchMetrics? development = null; ResearchMetrics? holdout = null;
            var sensitivity = new List<(decimal A, decimal B, decimal Cash, decimal Peak, decimal Fees, List<ResearchPoint> Curve, int Trades)>();
            foreach (var a in new[] { .8m, 1m, 1.2m }) foreach (var b in new[] { .8m, 1m, 1.2m }) sensitivity.Add((a, b, 10000m, 10000m, 0m, new(), 0));
            var adverseCash = 10000m; var adversePeak = adverseCash; var adverseFees = 0m; var adverseCount = 0; var adverseCurve = new List<ResearchPoint>();
            foreach (var schedule in Schedule())
            {
                ct.ThrowIfCancellationRequested(); progress?.Invoke($"{strategy}: treino {schedule.TrainFrom:yyyy-MM} / teste {schedule.TestFrom:yyyy-MM}{(schedule.Holdout ? " final reservado" : "")}");
                var trainFrom = LowerBound(candles, schedule.TrainFrom.ToUnixTimeMilliseconds());
                var testFrom = LowerBound(candles, schedule.TestFrom.ToUnixTimeMilliseconds());
                var testThrough = LowerBound(candles, schedule.TestUntil.ToUnixTimeMilliseconds()) - 1;
                var selected = Select(candles, trainFrom, testFrom - 1, strategy, ct);
                var run = ResearchReplay.Run(candles, testFrom, testThrough, strategy, selected.Parameters, cash, highWater, ct);
                cash = run.Metrics.FinalCash; highWater = run.HighWater; fees += run.Metrics.Fees; curve.AddRange(run.Curve);
                foreach (var t in run.Trades) trades.Add(t with { Sequence = trades.Count + 1 });
                folds.Add(new(candles[trainFrom].OpenTime, candles[testFrom - 1].CloseTime, candles[testFrom].OpenTime, candles[testThrough].CloseTime,
                    schedule.Holdout, selected.Sufficient, selected.Parameters, selected.Candidates, run.Metrics));
                var adverseParameters = selected.Parameters with { FeeRate = .002m, SlippageRate = .001m };
                var adverse = ResearchReplay.Run(candles, testFrom, testThrough, strategy, adverseParameters, adverseCash, adversePeak, ct);
                adverseCash = adverse.Metrics.FinalCash; adversePeak = adverse.HighWater; adverseFees += adverse.Metrics.Fees;
                adverseCount += adverse.Metrics.ClosedTrades; adverseCurve.AddRange(adverse.Curve);
                if (schedule.Holdout) holdout = run.Metrics;
                else
                {
                    for (var i = 0; i < sensitivity.Count; i++)
                    {
                        var s = sensitivity[i]; var p = Perturb(strategy, selected.Parameters, s.A, s.B);
                        var neighbor = ResearchReplay.Run(candles, testFrom, testThrough, strategy, p, s.Cash, s.Peak, ct);
                        s.Curve.AddRange(neighbor.Curve);
                        sensitivity[i] = (s.A, s.B, neighbor.Metrics.FinalCash, neighbor.HighWater, s.Fees + neighbor.Metrics.Fees, s.Curve, s.Trades + neighbor.Trades.Count);
                    }
                    development = Metrics(10000m, cash, fees, curve, trades.Count);
                }
            }
            var dev = development!; var last = holdout!; var complete = Metrics(10000m, cash, fees, curve, trades.Count);
            var holdoutStart = folds[^1].TestFrom;
            var developmentTrades = trades.Where(t => t.ExitTime < holdoutStart).ToList();
            var bootstrap = new[] { 3, 5, 10 }.Select(block => ResearchBootstrapEngine.Run(developmentTrades.Select(t => t.ReturnFraction).ToList(), block, 5000, Seed, ct)).ToList();
            var sensitivityResults = sensitivity.Select(s => new ResearchSensitivity(s.A, s.B, $"{s.A.ToString(System.Globalization.CultureInfo.InvariantCulture)} × {s.B.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                Metrics(10000m, s.Cash, s.Fees, s.Curve, s.Trades))).ToList();
            var neighbors = sensitivityResults.Where(s => s.FactorA != 1 || s.FactorB != 1).ToList();
            var center = sensitivityResults.Single(s => s.FactorA == 1 && s.FactorB == 1);
            if (center.Metrics != dev) throw new TradingValidationException("Trajetória central da sensibilidade divergiu do walk-forward.");
            var conservative = bootstrap.All(b => b.DrawdownP95 is not null) ? Math.Max(dev.MaxDrawdownPct, bootstrap.Max(b => b.DrawdownP95!.Value)) : (decimal?)null;
            var checks = new List<ResearchCheck>();
            var walkEnough = dev.ClosedTrades >= 100 && folds.All(f => f.TrainingSampleSufficient);
            var walkPositive = dev.ReturnPct > 0 && folds.Count(f => !f.Holdout && f.Test.ReturnPct > 0) >= 6 && dev.MaxDrawdownPct <= 15 && last.ReturnPct > 0;
            checks.Add(new("walk-forward", !walkEnough ? "Inconclusive" : walkPositive ? "Passed" : "Failed",
                $"{dev.ClosedTrades} operações no desenvolvimento; {folds.Count(f => !f.Holdout && f.Test.ReturnPct > 0)}/11 trimestres positivos. Inclui teste final reservado e limite de drawdown."));
            var neighborReturns = neighbors.Select(s => s.Metrics.ReturnPct).OrderBy(x => x).ToList();
            var medianNeighbor = (neighborReturns[3] + neighborReturns[4]) / 2;
            var plateau = neighbors.Count(s => s.Metrics.ReturnPct > 0) >= 6 && medianNeighbor > 0;
            checks.Add(new("sensitivity", dev.ClosedTrades < 100 ? "Inconclusive" : plateau ? "Passed" : "Failed", $"{neighbors.Count(s => s.Metrics.ReturnPct > 0)}/8 vizinhas positivas; o centro não é escolhido depois do teste."));
            checks.Add(new("block-bootstrap", conservative is null ? "Inconclusive" : conservative <= 15 && bootstrap.All(b => b.ReturnP5 > 0) ? "Passed" : "Failed", "5.000 trajetórias por bloco de 3/5/10 trades. Risco conservador inclui o drawdown horário observado."));
            var adverseMetrics = Metrics(10000m, adverseCash, adverseFees, adverseCurve, adverseCount);
            checks.Add(new("adverse-costs", adverseMetrics.ReturnPct > 0 ? "Passed" : "Failed", "Taxa 0,2% e slippage 0,1%, sem selecionar parâmetros novamente."));
            var verdict = checks.Any(c => c.State == "Failed") ? "Rejected" : checks.Any(c => c.State == "Inconclusive") ? "Inconclusive" : "FurtherValidationOnly";
            var first = LowerBound(candles, Schedule()[0].TestFrom.ToUnixTimeMilliseconds());
            var baseline = ResearchReplay.Run(candles, first, candles.Count - 1, strategy, new(), ct: ct);
            var benchmark = Benchmark(candles, first + 1, candles.Count - 1, new());
            results.Add(new(strategy, verdict, checks, dev, last, complete, adverseMetrics, baseline.Metrics, benchmark.Metrics, folds, sensitivityResults,
                bootstrap, conservative, conservative is > 0 ? Math.Min(1, TradingEngine.Money(15 / conservative.Value)) : conservative is 0 ? 1 : null,
                Daily(curve), Daily(benchmark.Curve), Daily(adverseCurve), trades));
        }
        return new(Version, protocolHash, generatedAt, dataset, Seed, false, "CC BY-NC-SA 4.0; Binance Vision attribution in data manifest", results);
    }
    public static int LowerBound(IReadOnlyList<Candle> candles, long time)
    {
        var lo = 0; var hi = candles.Count;
        while (lo < hi) { var mid = lo + (hi - lo) / 2; if (candles[mid].OpenTime < time) lo = mid + 1; else hi = mid; }
        return lo;
    }
    private static ResearchMetrics Metrics(decimal initial, decimal cash, decimal fees, IReadOnlyList<ResearchPoint> curve, int trades)
        => new(initial, cash, TradingEngine.Money((cash / initial - 1) * 100), curve.Count == 0 ? 0 : curve.Max(p => p.DrawdownPct), fees, trades);
    private static IReadOnlyList<ResearchPoint> Daily(IReadOnlyList<ResearchPoint> points)
        => points.GroupBy(p => p.Time / 86400000).Select(g => g.Last()).ToList();
    private static ResearchSimulation Benchmark(IReadOnlyList<Candle> candles, int from, int through, TradingParameters p)
    {
        var price = decimal.Ceiling(candles[from].Open * (1 + p.SlippageRate) / p.PriceTick) * p.PriceTick;
        var qty = decimal.Floor(p.InitialCash / (price * (1 + p.FeeRate)) / p.QuantityStep) * p.QuantityStep;
        var gross = TradingEngine.Money(qty * price); var fee = TradingEngine.Money(gross * p.FeeRate);
        var cash = p.InitialCash - gross - fee; var peak = p.InitialCash; var points = new List<ResearchPoint>();
        for (var i = from; i <= through; i++)
        {
            var equity = TradingEngine.Money(cash + qty * candles[i].Close);
            if (i == through)
            {
                var sell = decimal.Floor(candles[i].Close * (1 - p.SlippageRate) / p.PriceTick) * p.PriceTick;
                var proceeds = TradingEngine.Money(qty * sell); var exitFee = TradingEngine.Money(proceeds * p.FeeRate);
                cash = TradingEngine.Money(cash + proceeds - exitFee); fee += exitFee; equity = cash;
            }
            peak = Math.Max(peak, equity); points.Add(new(candles[i].CloseTime, equity, TradingEngine.Money(100 * (peak - equity) / peak)));
        }
        return new(Metrics(p.InitialCash, cash, fee, points, 1), peak, points, Array.Empty<ResearchTrade>());
    }
}
