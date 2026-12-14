using System.Globalization;

namespace CryptoDash.Application.Trading;

// Mesa multiestratégia: dez agentes, cada um com UMA regra diária determinística e carteira paper própria.
// Sem LLM, sem notícia, sem dinheiro real. O resultado de cada agente é recalculado a partir das velas
// públicas (determinístico e auditável): mesma regra + mesmos dados = mesmo resultado.
public record FundingPoint(long Time, decimal Rate);
public record DeskTarget(string? Asset, double Weight, string Reason);
public record DeskPosition(string? Asset, double Weight, int EntryIndex);
public record DeskTrade(string Asset, string EntryDate, string? ExitDate, double EntryPrice, double? ExitPrice, int Days, double? NetReturnPct, string EntryReason, string? ExitReason);
public record DeskPoint(string Date, double Equity);
public record DeskMetrics(string From, string To, int Days, double StartEquity, double FinalEquity, double NetPnl, double ReturnPct, double? CagrPct,
    double MaxDrawdownPct, double? Sharpe, int Trades, double? WinRatePct, double ExposurePct, double CostsPaid);
public record DeskRun(DeskMetrics Metrics, IReadOnlyList<DeskPoint> Curve, IReadOnlyList<DeskTrade> Trades, DeskTarget Next, DeskPosition Position);

public sealed class DeskMarket
{
    public const long Day = 86400000;
    public const string Btc = "BTCUSDT";
    public const string Carry = "BTC-CARRY";
    public long[] Days { get; }
    private readonly Dictionary<string, (double[] O, double[] H, double[] L, double[] C)> series = new();
    private readonly double[] funding; // soma das taxas de funding do dia (NaN = sem dado)
    private readonly Dictionary<string, double[]> cache = new();
    public IReadOnlyList<string> Symbols { get; }

    public DeskMarket(IReadOnlyDictionary<string, IReadOnlyList<Candle>> bars, IReadOnlyList<FundingPoint> btcFunding)
    {
        if (!bars.TryGetValue(Btc, out var btc) || btc.Count == 0) throw new TradingValidationException("Mesa exige histórico diário de BTCUSDT.");
        var ordered = btc.OrderBy(c => c.OpenTime).ToArray();
        for (var k = 0; k < ordered.Length; k++) {
            if (ordered[k].OpenTime % Day != 0) throw new TradingValidationException("Vela diária fora do fechamento UTC.");
            if (k > 0 && ordered[k].OpenTime - ordered[k - 1].OpenTime != Day) throw new TradingValidationException("Histórico diário de BTCUSDT com lacuna.");
        }
        Days = ordered.Select(c => c.OpenTime).ToArray();
        var index = Days.Select((d, k) => (d, k)).ToDictionary(x => x.d, x => x.k);
        foreach (var (symbol, list) in bars) {
            double[] Nan() { var a = new double[Days.Length]; Array.Fill(a, double.NaN); return a; }
            var (o, h, l, c) = (Nan(), Nan(), Nan(), Nan());
            foreach (var bar in list) {
                if (!index.TryGetValue(bar.OpenTime, out var k)) continue;
                if (bar.Close <= 0 || bar.Open <= 0 || bar.Low <= 0 || bar.High < bar.Low) continue;
                (o[k], h[k], l[k], c[k]) = ((double)bar.Open, (double)bar.High, (double)bar.Low, (double)bar.Close);
            }
            series[symbol] = (o, h, l, c);
        }
        Symbols = series.Keys.OrderBy(s => s, StringComparer.Ordinal).ToArray();
        funding = new double[Days.Length]; Array.Fill(funding, double.NaN);
        foreach (var f in btcFunding) {
            var day = f.Time - f.Time % Day;
            if (!index.TryGetValue(day, out var k)) continue;
            funding[k] = (double.IsNaN(funding[k]) ? 0 : funding[k]) + (double)f.Rate;
        }
    }

    public bool Has(string symbol) => series.ContainsKey(symbol);
    public double[] O(string s = Btc) => series[s].O;
    public double[] H(string s = Btc) => series[s].H;
    public double[] L(string s = Btc) => series[s].L;
    public double[] C(string s = Btc) => series[s].C;
    public double Funding(int i) => i >= 0 && i < funding.Length ? funding[i] : double.NaN;
    public string Date(int i) => DateTimeOffset.FromUnixTimeMilliseconds(Days[i]).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public int IndexOn(string isoDate) {
        var t = DateTimeOffset.Parse(isoDate + "T00:00:00Z", CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
        var k = Array.BinarySearch(Days, t); return k >= 0 ? k : ~k;
    }

    /// Daily return of holding the asset during day i (close i-1 -> close i). Carry = half the capital earns funding.
    public double Return(string asset, int i) {
        if (i <= 0) return 0;
        if (asset == Carry) { var f = Funding(i); return double.IsNaN(f) ? 0 : 0.5 * f; }
        var c = C(asset); return double.IsNaN(c[i]) || double.IsNaN(c[i - 1]) ? 0 : c[i] / c[i - 1] - 1;
    }
    public double Price(string asset, int i) => asset == Carry ? C()[i] : C(asset)[i];

    public double[] Cached(string key, Func<double[]> build) {
        lock (cache) { if (cache.TryGetValue(key, out var v)) return v; }
        var built = build(); lock (cache) cache[key] = built; return built;
    }
    public double[] Sma(int n, string s = Btc) => Cached($"sma{n}:{s}", () => Indicators.Sma(C(s), n));
    public double[] Ema(int n, string s = Btc) => Cached($"ema{n}:{s}", () => Indicators.Ema(C(s), n));
    public double[] StdDev(int n, string s = Btc) => Cached($"sd{n}:{s}", () => Indicators.StdDev(C(s), n));
    public double[] Rsi(int n, string s = Btc) => Cached($"rsi{n}:{s}", () => Indicators.RsiWilder(C(s), n));
    public double[] MacdSignal() => Cached("macdsig", () => Indicators.Ema(Macd(), 9));
    public double[] Macd() => Cached("macd", () => Ema(12).Zip(Ema(26), (a, b) => a - b).ToArray());
    public double[] Vol(int n) => Cached($"vol{n}", () => {
        var c = C(); var r = new double[c.Length]; Array.Fill(r, double.NaN);
        var rets = new double[c.Length]; for (var k = 1; k < c.Length; k++) rets[k] = Math.Log(c[k] / c[k - 1]);
        for (var k = n; k < c.Length; k++) {
            var w = rets[(k - n + 1)..(k + 1)]; var m = w.Average();
            r[k] = Math.Sqrt(w.Sum(x => (x - m) * (x - m)) / (n - 1)) * Math.Sqrt(365);
        }
        return r;
    });
}

public static class Indicators
{
    public static double[] Sma(double[] x, int n) {
        var r = new double[x.Length]; Array.Fill(r, double.NaN); double sum = 0; var valid = 0;
        for (var k = 0; k < x.Length; k++) {
            if (double.IsNaN(x[k])) { sum = 0; valid = 0; continue; }
            sum += x[k]; valid++;
            if (valid > n) sum -= x[k - n];
            if (valid >= n) r[k] = sum / n;
        }
        return r;
    }
    public static double[] Ema(double[] x, int n) {
        var r = new double[x.Length]; Array.Fill(r, double.NaN); var a = 2.0 / (n + 1); double e = double.NaN; var seen = 0;
        for (var k = 0; k < x.Length; k++) {
            if (double.IsNaN(x[k])) continue;
            e = double.IsNaN(e) ? x[k] : a * x[k] + (1 - a) * e; seen++;
            if (seen >= n) r[k] = e;
        }
        return r;
    }
    public static double[] StdDev(double[] x, int n) {
        var r = new double[x.Length]; Array.Fill(r, double.NaN);
        for (var k = n - 1; k < x.Length; k++) {
            var w = x[(k - n + 1)..(k + 1)]; if (w.Any(double.IsNaN)) continue;
            var m = w.Average(); r[k] = Math.Sqrt(w.Sum(v => (v - m) * (v - m)) / n);
        }
        return r;
    }
    public static double[] RsiWilder(double[] x, int n) {
        var r = new double[x.Length]; Array.Fill(r, double.NaN); double up = 0, down = 0;
        for (var k = 1; k < x.Length; k++) {
            var d = x[k] - x[k - 1]; var u = Math.Max(d, 0); var dn = Math.Max(-d, 0);
            if (k <= n) { up += u / n; down += dn / n; if (k < n) continue; }
            else { up = (up * (n - 1) + u) / n; down = (down * (n - 1) + dn) / n; }
            r[k] = down == 0 ? 100 : 100 - 100 / (1 + up / down);
        }
        return r;
    }
}

public abstract class DeskStrategy
{
    public abstract string Id { get; }
    public abstract string Agent { get; }
    public abstract string Name { get; }
    public abstract string Family { get; }
    public abstract string Entry { get; }
    public abstract string Exit { get; }
    public virtual string Market => "BTC/USDT spot, long ou caixa";
    public abstract DeskTarget Decide(DeskMarket m, int i, DeskPosition current);
    protected static DeskTarget Long(string reason, string asset = DeskMarket.Btc, double weight = 1) => new(asset, weight, reason);
    protected static DeskTarget Flat(string reason) => new(null, 0, reason);
    protected static DeskTarget Keep(DeskPosition p, string reason) => new(p.Asset, p.Weight, reason);
    protected static bool Ok(params double[] v) => v.All(x => !double.IsNaN(x));
}

public sealed class TsMomentum60 : DeskStrategy
{
    public override string Id => "tsmom60"; public override string Agent => "Atlas"; public override string Name => "Momentum 60 dias";
    public override string Family => "Tendência";
    public override string Entry => "Fechamento de hoje acima do fechamento de 60 dias atrás.";
    public override string Exit => "Fechamento de hoje igual ou abaixo do de 60 dias atrás.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var c = m.C(); if (i < 60 || !Ok(c[i], c[i - 60])) return Flat("Histórico insuficiente");
        return c[i] / c[i - 60] > 1 ? Long($"Alta de {(c[i] / c[i - 60] - 1) * 100:F1}% em 60 dias") : Flat($"Queda de {(1 - c[i] / c[i - 60]) * 100:F1}% em 60 dias");
    }
}

public sealed class GoldenCross : DeskStrategy
{
    public override string Id => "golden-cross"; public override string Agent => "Orion"; public override string Name => "Cruz dourada / cruz da morte";
    public override string Family => "Tendência (médias)";
    public override string Entry => "Média de 50 dias cruza para cima da média de 200 dias (cruz dourada) e permanece acima.";
    public override string Exit => "Média de 50 cruza para baixo da de 200 (cruz da morte).";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var (f, s) = (m.Sma(50)[i], m.Sma(200)[i]); if (!Ok(f, s)) return Flat("Histórico insuficiente");
        return f > s ? Long("Média 50 acima da 200 (cruz dourada vigente)") : Flat("Média 50 abaixo da 200 (cruz da morte vigente)");
    }
}

public sealed class DonchianBreakout : DeskStrategy
{
    public override string Id => "donchian"; public override string Agent => "Bolt"; public override string Name => "Rompimento de 20 dias (Donchian)";
    public override string Family => "Rompimento";
    public override string Entry => "Fechamento acima da máxima dos 20 dias anteriores.";
    public override string Exit => "Fechamento abaixo da mínima dos 10 dias anteriores.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        if (i < 21) return Flat("Histórico insuficiente");
        var (c, h, l) = (m.C(), m.H(), m.L());
        if (p.Asset is null) {
            var top = h[(i - 20)..i].Max(); return c[i] > top ? Long($"Rompeu a máxima de 20 dias ({top:N0})") : Flat("Sem rompimento");
        }
        var floor = l[(i - 10)..i].Min(); return c[i] < floor ? Flat($"Perdeu a mínima de 10 dias ({floor:N0})") : Keep(p, "Tendência mantida acima da mínima de 10 dias");
    }
}

public sealed class MacdCross : DeskStrategy
{
    public override string Id => "macd"; public override string Agent => "Pulse"; public override string Name => "Cruzamento MACD 12/26/9";
    public override string Family => "Momentum (osciladores)";
    public override string Entry => "Linha MACD acima da linha de sinal.";
    public override string Exit => "Linha MACD abaixo da linha de sinal.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var (a, s) = (m.Macd()[i], m.MacdSignal()[i]); if (!Ok(a, s) || i < 40) return Flat("Histórico insuficiente");
        return a > s ? Long("MACD acima do sinal") : Flat("MACD abaixo do sinal");
    }
}

public sealed class Rsi2Reversion : DeskStrategy
{
    public override string Id => "rsi2"; public override string Agent => "Vera"; public override string Name => "RSI(2) sobrevendido em tendência de alta";
    public override string Family => "Reversão à média";
    public override string Entry => "RSI de 2 dias abaixo de 10 com preço acima da média de 200 dias (queda curta dentro de alta longa).";
    public override string Exit => "Fechamento acima da média de 5 dias, ou 10 dias corridos na posição.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var (c, r, s200, s5) = (m.C()[i], m.Rsi(2)[i], m.Sma(200)[i], m.Sma(5)[i]); if (!Ok(r, s200, s5)) return Flat("Histórico insuficiente");
        if (p.Asset is null) return r < 10 && c > s200 ? Long($"RSI(2) {r:F1} acima da média 200") : Flat($"RSI(2) {r:F1}, sem sobrevenda em alta");
        if (c > s5) return Flat("Voltou acima da média de 5 dias");
        return i - p.EntryIndex >= 10 ? Flat("Saída por tempo (10 dias)") : Keep(p, "Aguardando retorno à média de 5 dias");
    }
}

public sealed class BollingerReversion : DeskStrategy
{
    public override string Id => "bollinger"; public override string Agent => "Lyra"; public override string Name => "Bandas de Bollinger 20/2";
    public override string Family => "Reversão à média (volatilidade)";
    public override string Entry => "Fechamento abaixo da banda inferior (média 20 − 2 desvios).";
    public override string Exit => "Fechamento de volta na média de 20 dias, ou 10 dias corridos na posição.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var (c, mid, sd) = (m.C()[i], m.Sma(20)[i], m.StdDev(20)[i]); if (!Ok(mid, sd)) return Flat("Histórico insuficiente");
        if (p.Asset is null) return c < mid - 2 * sd ? Long("Fechou abaixo da banda inferior") : Flat("Dentro das bandas");
        if (c >= mid) return Flat("Voltou à média de 20 dias");
        return i - p.EntryIndex >= 10 ? Flat("Saída por tempo (10 dias)") : Keep(p, "Aguardando retorno à média");
    }
}

public sealed class CandlePatterns : DeskStrategy
{
    public override string Id => "candles"; public override string Agent => "Iris"; public override string Name => "Padrões de candle (martelo e engolfo)";
    public override string Family => "Price action";
    public override string Entry => "Martelo ou engolfo de alta em fechamento abaixo da média de 20 dias (fundo de correção).";
    public override string Exit => "Estrela cadente ou engolfo de baixa, ou 5 dias corridos na posição.";
    public static bool Hammer(double o, double h, double l, double c) {
        var body = Math.Abs(c - o); var lower = Math.Min(o, c) - l; var upper = h - Math.Max(o, c);
        return h > l && body > 0 && body <= (h - l) * 0.35 && lower >= 2 * body && upper <= body;
    }
    public static bool ShootingStar(double o, double h, double l, double c) => Hammer(-o, -l, -h, -c);
    public static bool BullishEngulfing(double o1, double c1, double o, double c) => c1 < o1 && c > o && o <= c1 && c >= o1 && (c - o) > (o1 - c1);
    public static bool BearishEngulfing(double o1, double c1, double o, double c) => c1 > o1 && c < o && o >= c1 && c <= o1 && (o - c) > (c1 - o1);
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        if (i < 21) return Flat("Histórico insuficiente");
        var (o, h, l, c, s20) = (m.O(), m.H(), m.L(), m.C(), m.Sma(20)[i]);
        if (p.Asset is null) {
            if (c[i] >= s20) return Flat("Sem correção (acima da média 20)");
            if (Hammer(o[i], h[i], l[i], c[i])) return Long("Martelo após queda");
            if (BullishEngulfing(o[i - 1], c[i - 1], o[i], c[i])) return Long("Engolfo de alta após queda");
            return Flat("Nenhum padrão de reversão");
        }
        if (ShootingStar(o[i], h[i], l[i], c[i])) return Flat("Estrela cadente");
        if (BearishEngulfing(o[i - 1], c[i - 1], o[i], c[i])) return Flat("Engolfo de baixa");
        return i - p.EntryIndex >= 5 ? Flat("Saída por tempo (5 dias)") : Keep(p, "Padrão de alta em andamento");
    }
}

public sealed class VolTargetTrend : DeskStrategy
{
    public const double TargetVol = 0.50;
    public override string Id => "vol-target"; public override string Agent => "Vault"; public override string Name => "Tendência com alvo de volatilidade";
    public override string Family => "Gestão de risco";
    public override string Entry => "Preço acima da média de 100 dias; tamanho = 50% ÷ volatilidade anual de 30 dias (máx. 100%).";
    public override string Exit => "Preço abaixo da média de 100 dias. Ajusta o tamanho só quando muda 10 pontos ou mais.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var (c, s, v) = (m.C()[i], m.Sma(100)[i], m.Vol(30)[i]); if (!Ok(s, v) || v <= 0) return Flat("Histórico insuficiente");
        if (c <= s) return Flat("Abaixo da média de 100 dias");
        var w = Math.Round(Math.Min(1, TargetVol / v), 2);
        if (p.Asset is not null && Math.Abs(w - p.Weight) < 0.10) return Keep(p, $"Tamanho mantido (vol {v * 100:F0}%)");
        return Long($"Vol 30d {v * 100:F0}%: exposição {w * 100:F0}%", weight: w);
    }
}

public sealed class RelativeRotation : DeskStrategy
{
    public static readonly string[] Universe = ["BTCUSDT", "ETHUSDT", "BNBUSDT", "SOLUSDT", "XRPUSDT", "ADAUSDT", "DOGEUSDT", "AVAXUSDT", "DOTUSDT", "LINKUSDT"];
    public override string Id => "rotation"; public override string Agent => "Nova"; public override string Name => "Rotação semanal entre 10 moedas";
    public override string Family => "Momentum relativo";
    public override string Market => "Top 10 spot (BTC, ETH, BNB, SOL, XRP, ADA, DOGE, AVAX, DOT, LINK), long ou caixa";
    public override string Entry => "Toda segunda-feira compra a moeda com maior alta em 30 dias, se essa alta for positiva.";
    public override string Exit => "Na segunda seguinte troca pela nova líder, ou vai para caixa se nenhuma subiu.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        if (i < 31) return Flat("Histórico insuficiente");
        var monday = DateTimeOffset.FromUnixTimeMilliseconds(m.Days[i]).DayOfWeek == DayOfWeek.Sunday; // fechamento de domingo decide a semana
        if (!monday && p.Asset is not null) return Keep(p, "Rebalanceia só no fechamento de domingo");
        if (!monday) return Flat("Aguardando o fechamento de domingo");
        var best = Universe.Where(m.Has).Select(s => (s, c: m.C(s)))
            .Where(x => Ok(x.c[i], x.c[i - 30])).Select(x => (x.s, mom: x.c[i] / x.c[i - 30] - 1)).OrderByDescending(x => x.mom).ThenBy(x => x.s, StringComparer.Ordinal).FirstOrDefault();
        if (best.s is null) return Flat("Sem dados");
        return best.mom > 0 ? Long($"{best.s[..^4]} lidera com +{best.mom * 100:F1}% em 30 dias", best.s) : Flat("Nenhuma moeda subiu em 30 dias");
    }
}

public sealed class FundingCarry : DeskStrategy
{
    public const double Enter = 0.0001, ExitBelow = 0.00005;
    public override string Id => "funding-carry"; public override string Agent => "Echo"; public override string Name => "Carry de funding (delta neutro)";
    public override string Family => "Carry / renda";
    public override string Market => "BTC spot comprado + perpétuo vendido (metade do capital em cada perna)";
    public override string Entry => "Média de 3 dias do funding do BTC ≥ 0,010% a cada 8h: compra spot e vende o perpétuo, sem exposição ao preço.";
    public override string Exit => "Média de 3 dias cai abaixo de 0,005% a cada 8h.";
    public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) {
        var days = new[] { m.Funding(i), m.Funding(i - 1), m.Funding(i - 2) };
        if (days.Any(double.IsNaN)) return Flat("Funding indisponível");
        var per8h = days.Average() / 3;
        var text = $"funding médio {per8h * 100:F4}%/8h";
        if (p.Asset is null) return per8h >= Enter ? Long($"Abre carry: {text}", DeskMarket.Carry) : Flat($"Sem carry: {text}");
        return per8h < ExitBelow ? Flat($"Fecha carry: {text}") : Keep(p, $"Mantém carry: {text}");
    }
}

public static class StrategyDesk
{
    public const string Version = "strategy-desk-v1";
    public const double FeeRate = 0.0010, SlippageRate = 0.0005; // por lado; 0,30% ida e volta
    public const double CostPerSide = FeeRate + SlippageRate;
    public const int ReviewDays = 90;
    public static readonly IReadOnlyList<DeskStrategy> Agents = [
        new TsMomentum60(), new GoldenCross(), new DonchianBreakout(), new MacdCross(), new Rsi2Reversion(),
        new BollingerReversion(), new CandlePatterns(), new VolTargetTrend(), new RelativeRotation(), new FundingCarry()];

    /// Equity starts at the close of day `from - 1` (cash); decisions at each close take effect the next day.
    public static DeskRun Simulate(DeskStrategy strategy, DeskMarket m, int from, int to, double capital)
    {
        if (from < 1 || to >= m.Days.Length || from > to) throw new TradingValidationException("Intervalo de simulação inválido.");
        // A carteira começa em caixa no fechamento de from-1; regras com estado esperam um sinal novo de entrada.
        var position = new DeskPosition(null, 0, 0);
        var equity = capital; var peak = capital; var maxDd = 0.0; var costs = 0.0; var exposed = 0;
        var curve = new List<DeskPoint> { new(m.Date(from - 1), capital) };
        var rets = new List<double>(); var trades = new List<DeskTrade>();
        (string Asset, int Index, double Equity, double Price, string Reason)? open = null;
        var target = strategy.Decide(m, from - 1, position);
        void Apply(int k, DeskTarget t) {
            if (t.Asset is not null && t.Asset == position.Asset) {
                var delta = Math.Abs(t.Weight - position.Weight); if (delta <= 1e-9) return;
                var adjust = equity * delta * CostPerSide; equity -= adjust; costs += adjust; position = position with { Weight = t.Weight }; return;
            }
            if (t.Asset is null && position.Asset is null) return;
            if (position.Asset is not null && open is { } o) {
                var sell = equity * position.Weight * CostPerSide; equity -= sell; costs += sell;
                trades.Add(new(o.Asset, m.Date(o.Index), m.Date(k), o.Price, m.Price(o.Asset, k), k - o.Index, Math.Round((equity / o.Equity - 1) * 100, 2), o.Reason, t.Reason)); open = null;
            }
            if (t.Asset is not null) {
                open = (t.Asset, k, equity, m.Price(t.Asset, k), t.Reason);
                var buy = equity * t.Weight * CostPerSide; equity -= buy; costs += buy;
            }
            position = Next(position, t, k);
        }
        Apply(from - 1, target);
        for (var i = from; i <= to; i++) {
            var before = equity;
            if (position.Asset is not null) { equity *= 1 + position.Weight * m.Return(position.Asset, i); exposed++; }
            target = strategy.Decide(m, i, position);
            if (i < to) Apply(i, target);
            rets.Add(equity / before - 1);
            peak = Math.Max(peak, equity); maxDd = Math.Max(maxDd, 1 - equity / peak);
            curve.Add(new(m.Date(i), Math.Round(equity, 2)));
        }
        if (open is { } last) trades.Add(new(last.Asset, m.Date(last.Index), null, last.Price, null, to - last.Index, Math.Round((equity / last.Equity - 1) * 100, 2), last.Reason, null));
        var days = to - from + 1; var mean = rets.Average(); var sd = Math.Sqrt(rets.Sum(r => (r - mean) * (r - mean)) / Math.Max(1, rets.Count - 1));
        var closed = trades.Where(t => t.ExitDate is not null).ToArray();
        var metrics = new DeskMetrics(m.Date(from), m.Date(to), days, capital, Math.Round(equity, 2), Math.Round(equity - capital, 2),
            Math.Round((equity / capital - 1) * 100, 2), days >= 365 ? Math.Round((Math.Pow(equity / capital, 365.0 / days) - 1) * 100, 2) : null,
            Math.Round(maxDd * 100, 2), sd > 0 && days >= 30 ? Math.Round(mean / sd * Math.Sqrt(365), 2) : null, trades.Count,
            closed.Length > 0 ? Math.Round(100.0 * closed.Count(t => t.NetReturnPct > 0) / closed.Length, 1) : null,
            Math.Round(100.0 * exposed / days, 1), Math.Round(costs, 2));
        return new(metrics, curve, trades, target, position);
    }

    public static readonly DeskStrategy Benchmark = new HoldBtc();
    public static DeskRun BuyAndHold(DeskMarket m, int from, int to, double capital) => Simulate(Benchmark, m, from, to, capital);

    private static DeskPosition Next(DeskPosition p, DeskTarget t, int k) =>
        t.Asset is null ? new(null, 0, 0) : t.Asset == p.Asset ? p with { Weight = t.Weight } : new(t.Asset, t.Weight, k);

    /// Regra de corte pré-registrada: depois de 90 dias de paper, agente com resultado líquido negativo E Sharpe negativo deve ser cortado.
    public static string CutStatus(DeskMetrics paper) =>
        paper.Days < ReviewDays ? "EmObservacao" : paper.ReturnPct < 0 && (paper.Sharpe ?? 0) < 0 ? "Cortar" : "Manter";

    private sealed class HoldBtc : DeskStrategy
    {
        public override string Id => "buy-and-hold"; public override string Agent => "Referência"; public override string Name => "Comprar e segurar BTC";
        public override string Family => "Referência"; public override string Market => "BTC/USDT spot";
        public override string Entry => "Compra no primeiro dia."; public override string Exit => "Nunca vende.";
        public override DeskTarget Decide(DeskMarket m, int i, DeskPosition p) => Long("Referência passiva");
    }
}
