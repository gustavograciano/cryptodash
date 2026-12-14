using System.Globalization;

namespace CryptoDash.Application.Trading.B3;

public sealed class B3FloorOptions
{
    public bool Enabled { get; set; } = true;
    /// Pasta onde o coletor MT5 grava WIN_M1.csv e WDO_M1.csv.
    public string DataDirectory { get; set; } = "data/b3";
    /// Primeiro pregão do paper prospectivo.
    public string PaperStart { get; set; } = "2026-12-15";
    /// Período lacrado (holdout): não é exibido antes de um teste pré-registrado.
    public string HoldoutFrom { get; set; } = "2025-01-01";
    public double CapitalBrl { get; set; } = 10_000;
    public double UsdBrl { get; set; } = 5.80;
    public double SlippageTicks { get; set; } = 1;
    public string OpeningRangeEnd { get; set; } = "10:00";
    public string FlatBy { get; set; } = "17:50";
    public int CacheMinutes { get; set; } = 5;
    public void Validate()
    {
        foreach (var (name, value) in new[] { ("PaperStart", PaperStart), ("HoldoutFrom", HoldoutFrom) })
            if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new InvalidOperationException($"B3Floor:{name} deve ser yyyy-MM-dd.");
        if (DateOnly.Parse(HoldoutFrom, CultureInfo.InvariantCulture) > DateOnly.Parse(PaperStart, CultureInfo.InvariantCulture)) throw new InvalidOperationException("B3Floor:HoldoutFrom deve ser anterior a PaperStart.");
        if (CapitalBrl is <= 0 or > 10_000_000) throw new InvalidOperationException("B3Floor:CapitalBrl inválido.");
        if (UsdBrl is < 1 or > 20) throw new InvalidOperationException("B3Floor:UsdBrl inválido.");
        if (SlippageTicks is < 0 or > 20) throw new InvalidOperationException("B3Floor:SlippageTicks inválido.");
        if (!TimeOnly.TryParse(OpeningRangeEnd, CultureInfo.InvariantCulture, out var r) || !TimeOnly.TryParse(FlatBy, CultureInfo.InvariantCulture, out var f) || r >= f)
            throw new InvalidOperationException("B3Floor:OpeningRangeEnd e FlatBy devem ser HH:mm, com a faixa antes da zeragem.");
        if (CacheMinutes is < 1 or > 1440) throw new InvalidOperationException("B3Floor:CacheMinutes inválido.");
    }
}

public sealed record B3Trade(string Date, string Code, int Side, string EntryTime, double Entry, string ExitTime, double Exit, double Points, double NetBrl, string ExitReason);
public sealed record B3Day(string Date, double NetBrl, B3Trade? Trade);
public sealed record B3Metrics(string From, string To, int Sessions, int Trades, double NetBrl, double GrossBrl, double CostsBrl, double? WinRatePct,
    double MaxDrawdownBrl, double? Sharpe, double TaxBrl, double AfterTaxBrl);
public sealed record B3AgentReport(string Id, string Agent, string Name, string Symbol, string Role, string Status, string Entry, string Exit,
    B3Metrics? Development, B3Metrics? Paper, IReadOnlyList<B3Trade> RecentTrades, IReadOnlyList<B3Point> PaperCurve, string CutStatus);
public sealed record B3Point(string Date, double EquityBrl);
public sealed record B3DataStatus(bool Available, int Bars, string? From, string? To, string Source);
public sealed record B3ContractStatus(string Symbol, string Name, string CurrentCode, string Expiry, string RollBy, string ExpiryRule, double PointValueBrl,
    double TickPoints, double TickValueBrl, double FeePerSideBrl, double RoundTripBrl, double RoundTripPoints, B3DataStatus Data);
public sealed record B3FloorReport(string Version, string State, string? Message, string PaperStart, string HoldoutFrom, string HoldoutTo,
    double CapitalBrl, double SlippageTicks, double UsdBrl, bool RealMoneyEnabled, IReadOnlyList<B3ContractStatus> Contracts,
    IReadOnlyList<B3AgentReport> Agents, string[] Notes);

/// Controle pré-registrado do andar: rompimento da faixa de abertura (ORB), 1 contrato, long/short, uma operação por pregão.
/// Faixa = máxima/mínima das barras de 09:00 até OpeningRangeEnd. Entrada na abertura da barra seguinte ao primeiro fechamento
/// fora da faixa; stop no lado oposto da faixa (gap executa na abertura, pior caso); zeragem obrigatória em FlatBy.
public static class OpeningRangeBreakout
{
    public static IReadOnlyList<B3Day> Run(B3ContractSpec spec, IReadOnlyList<B3Bar> bars, TimeOnly rangeEnd, TimeOnly flatBy, double costPerSidePoints)
    {
        var days = new List<B3Day>();
        var open = new TimeOnly(9, 0);
        foreach (var session in bars.GroupBy(b => DateOnly.FromDateTime(b.Time)).OrderBy(g => g.Key)) {
            var date = session.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var day = session.Where(b => TimeOnly.FromDateTime(b.Time) >= open && TimeOnly.FromDateTime(b.Time) < flatBy).OrderBy(b => b.Time).ToArray();
            var range = day.Where(b => TimeOnly.FromDateTime(b.Time) < rangeEnd).ToArray();
            var after = day.Where(b => TimeOnly.FromDateTime(b.Time) >= rangeEnd).ToArray();
            if (range.Length == 0 || after.Length < 2) { days.Add(new(date, 0, null)); continue; }
            double hi = range.Max(b => b.High), lo = range.Min(b => b.Low);
            B3Trade? trade = null;
            for (var i = 0; i < after.Length - 1 && trade is null; i++) {
                var c = after[i].Close;
                if (c <= hi && c >= lo) continue;
                var side = c > hi ? 1 : -1; var stop = side == 1 ? lo : hi;
                var entryBar = after[i + 1]; var entry = entryBar.Open;
                var exit = after[^1].Close; var exitTime = after[^1].Time; var reason = "Zeragem";
                for (var j = i + 1; j < after.Length; j++) {
                    var b = after[j];
                    var hit = side == 1 ? b.Low <= stop : b.High >= stop;
                    if (!hit) continue;
                    // Gap através do stop executa na abertura (pior caso); na barra de entrada o stop só vale depois da entrada.
                    exit = side == 1 ? Math.Min(stop, b.Open) : Math.Max(stop, b.Open);
                    exitTime = b.Time; reason = "Stop"; break;
                }
                var points = side * (exit - entry) - 2 * costPerSidePoints;
                var code = B3Contracts.Current(spec.Symbol, session.Key).Code;
                trade = new(date, code, side, entryBar.Time.ToString("HH:mm", CultureInfo.InvariantCulture), entry,
                    exitTime.ToString("HH:mm", CultureInfo.InvariantCulture), exit, Math.Round(points, 4), Math.Round(points * spec.PointValueBrl, 2), reason);
            }
            days.Add(new(date, trade?.NetBrl ?? 0, trade));
        }
        return days;
    }

    public static B3Metrics? Metrics(IReadOnlyList<B3Day> days, double capitalBrl, double costPerTradeBrl)
    {
        if (days.Count == 0) return null;
        var trades = days.Where(d => d.Trade is not null).Select(d => d.Trade!).ToArray();
        double equity = 0, peak = 0, dd = 0;
        foreach (var d in days) { equity += d.NetBrl; peak = Math.Max(peak, equity); dd = Math.Max(dd, peak - equity); }
        var rets = days.Select(d => d.NetBrl / capitalBrl).ToArray();
        double? sharpe = null;
        if (rets.Length >= 20) {
            var mean = rets.Average(); var sd = Math.Sqrt(rets.Sum(r => (r - mean) * (r - mean)) / (rets.Length - 1));
            sharpe = sd > 0 ? Math.Round(mean / sd * Math.Sqrt(252), 3) : null;
        }
        var net = days.Sum(d => d.NetBrl);
        var tax = B3Tax.DayTrade(days.GroupBy(d => d.Date[..7]).Select(g => (g.Key, g.Sum(x => x.NetBrl)))).Sum(m => m.TaxBrl);
        return new(days[0].Date, days[^1].Date, days.Count, trades.Length, Math.Round(net, 2), Math.Round(net + trades.Length * costPerTradeBrl, 2),
            Math.Round(trades.Length * costPerTradeBrl, 2), trades.Length > 0 ? Math.Round(100.0 * trades.Count(t => t.NetBrl > 0) / trades.Length, 1) : null,
            Math.Round(dd, 2), sharpe, Math.Round(tax, 2), Math.Round(net - tax, 2));
    }

    /// Mesma regra de corte da mesa cripto: após 90 pregões de paper, resultado líquido e Sharpe negativos = cortar.
    public static string CutStatus(B3Metrics? paper) => paper is null ? "AguardandoInicio"
        : paper.Sessions < 90 ? "EmObservacao"
        : paper.NetBrl < 0 && (paper.Sharpe ?? 0) < 0 ? "Cortar" : "Manter";
}

public sealed class B3FloorService(IB3BarSource source, B3FloorOptions options, TimeProvider clock)
{
    public const string Version = "andar-b3-v1";
    private readonly SemaphoreSlim gate = new(1, 1);
    private (B3FloorReport Report, DateTimeOffset At)? cached;
    public static readonly string[] Notes = [
        "Somente paper. O andar B3 não envia ordem a nenhuma corretora; dinheiro real continua bloqueado.",
        "Custo por lado = emolumentos de day trade da B3 (faixa de menor volume) + slippage em ticks. Corretagem considerada zero.",
        "IR de day trade (20% sobre o lucro mensal, prejuízo compensado) é estimado à parte e não muda o sinal.",
        "O período lacrado não é exibido: fica guardado para testar uma hipótese pré-registrada uma única vez.",
        "Agentes de estratégia só entram depois de escritos como regra fixa e aprovados no estudo. O rompimento da faixa de abertura é o controle.",
        "Estudo de viabilidade (14/12/2026): 0 de 50 regras de livro aprovadas com dados aproximados. Ver docs/produto/ANDAR-B3.md."];

    public static readonly (string Id, string Agent, string Symbol)[] Controls = [("orb-win", "Aurora", "WIN"), ("orb-wdo", "Brisa", "WDO")];
    public static readonly (string Id, string Agent)[] Slots = [("setup-1", "Vaga 1"), ("setup-2", "Vaga 2"), ("setup-3", "Vaga 3")];

    public async Task<B3FloorReport> GetAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!options.Enabled) return Build(new Dictionary<string, B3Series?>(), options, now, disabled: true);
        if (cached is { } c && now - c.At < TimeSpan.FromMinutes(options.CacheMinutes)) return c.Report;
        await gate.WaitAsync(ct);
        try {
            if (cached is { } again && now - again.At < TimeSpan.FromMinutes(options.CacheMinutes)) return again.Report;
            var series = new Dictionary<string, B3Series?>();
            string? error = null;
            foreach (var spec in B3Contracts.All) {
                try { series[spec.Symbol] = await source.LoadAsync(spec.Symbol, ct); }
                catch (Exception e) when (e is IOException or InvalidDataException or FormatException or UnauthorizedAccessException) {
                    series[spec.Symbol] = null; error = $"Arquivo de {spec.Symbol} ilegível: {e.Message}";
                }
            }
            var report = Build(series, options, now, error: error);
            cached = (report, now);
            return report;
        } finally { gate.Release(); }
    }

    public static B3FloorReport Build(IReadOnlyDictionary<string, B3Series?> series, B3FloorOptions o, DateTimeOffset now, bool disabled = false, string? error = null)
    {
        var brt = now.ToOffset(TimeSpan.FromHours(-3));
        var today = DateOnly.FromDateTime(brt.DateTime);
        var paperStart = DateOnly.Parse(o.PaperStart, CultureInfo.InvariantCulture);
        var holdoutFrom = DateOnly.Parse(o.HoldoutFrom, CultureInfo.InvariantCulture);
        var rangeEnd = TimeOnly.Parse(o.OpeningRangeEnd, CultureInfo.InvariantCulture);
        var flatBy = TimeOnly.Parse(o.FlatBy, CultureInfo.InvariantCulture);

        // Só barras já fechadas (a barra de 1 min das hh:mm fecha em hh:mm+1).
        IReadOnlyList<B3Bar> Closed(string symbol) => series.TryGetValue(symbol, out var s) && s is not null
            ? s.Bars.Where(b => b.Time.AddMinutes(1) <= brt.DateTime).ToArray() : [];

        var contracts = B3Contracts.All.Select(spec => {
            var (code, expiry, rollBy) = B3Contracts.Current(spec.Symbol, today);
            var bars = Closed(spec.Symbol);
            var src = series.TryGetValue(spec.Symbol, out var s) && s is not null ? s.Source : $"{spec.Symbol}_M1.csv não encontrado";
            var data = new B3DataStatus(bars.Count > 0, bars.Count, bars.Count > 0 ? bars[0].Time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : null,
                bars.Count > 0 ? bars[^1].Time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : null, src);
            var perSide = spec.CostPerSidePoints(o.UsdBrl, o.SlippageTicks);
            return new B3ContractStatus(spec.Symbol, spec.Name, code, Iso(expiry), Iso(rollBy), spec.ExpiryRule, spec.PointValueBrl, spec.TickPoints, spec.TickValueBrl,
                Math.Round(spec.FeePerSideBrl(o.UsdBrl), 2), Math.Round(spec.RoundTripBrl(o.UsdBrl, o.SlippageTicks), 2), Math.Round(2 * perSide, 3), data);
        }).ToArray();

        var agents = new List<B3AgentReport>();
        foreach (var (id, agent, symbol) in Controls) {
            var spec = B3Contracts.Get(symbol);
            var perSide = spec.CostPerSidePoints(o.UsdBrl, o.SlippageTicks);
            var days = OpeningRangeBreakout.Run(spec, Closed(symbol), rangeEnd, flatBy, perSide);
            var dev = days.Where(d => DateOnly.Parse(d.Date, CultureInfo.InvariantCulture) < holdoutFrom).ToArray();
            var paper = days.Where(d => DateOnly.Parse(d.Date, CultureInfo.InvariantCulture) >= paperStart).ToArray();
            var roundTrip = spec.RoundTripBrl(o.UsdBrl, o.SlippageTicks);
            var devM = OpeningRangeBreakout.Metrics(dev, o.CapitalBrl, roundTrip);
            var paperM = OpeningRangeBreakout.Metrics(paper, o.CapitalBrl, roundTrip);
            var eq = o.CapitalBrl; var curve = paper.Select(d => new B3Point(d.Date, Math.Round(eq += d.NetBrl, 2))).ToArray();
            var status = days.Count == 0 ? "AguardandoDados" : paper.Length == 0 ? "AguardandoInicio" : "Rodando";
            agents.Add(new(id, agent, $"Rompimento da faixa de abertura · {symbol}", symbol, "Controle", status,
                $"Faixa de 09:00 a {o.OpeningRangeEnd}. Fechamento de 1 min acima da máxima compra 1 contrato; abaixo da mínima vende. Entra na abertura do minuto seguinte. Uma operação por pregão.",
                $"Stop no lado oposto da faixa; zeragem obrigatória às {o.FlatBy}.",
                devM, paperM, paper.Where(d => d.Trade is not null).Select(d => d.Trade!).TakeLast(20).ToArray(), curve, OpeningRangeBreakout.CutStatus(paperM)));
        }
        foreach (var (id, agent) in Slots)
            agents.Add(new(id, agent, "Setup do trader (a definir)", "WIN/WDO", "Vaga", "AguardandoRegra",
                "Entra quando o setup estiver escrito como regra fixa (horário, gatilho, stop, alvo, saída por tempo) e pré-registrado.",
                "Só vira agente se passar no estudo com dados reais e período lacrado.", null, null, [], [], "AguardandoRegra"));

        var anyData = contracts.Any(c => c.Data.Available);
        var state = disabled ? "Desativado" : !anyData ? "AguardandoDados" : today < paperStart ? "AguardandoInicio" : "Rodando";
        var message = disabled ? "Andar B3 desativado (B3Floor:Enabled)." : error
            ?? (!anyData ? $"Sem barras do MT5 em {o.DataDirectory}. Rode o coletor (tools/b3-coletor) no PC com o MetaTrader 5 da corretora aberto." : null);
        return new(Version, state, message, o.PaperStart, o.HoldoutFrom, Iso(paperStart.AddDays(-1)), o.CapitalBrl, o.SlippageTicks, o.UsdBrl, false,
            contracts, agents, Notes);
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
