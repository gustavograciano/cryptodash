using System.Globalization;

namespace CryptoDash.Application.Trading;

public record DeskMarketData(IReadOnlyDictionary<string, IReadOnlyList<Candle>> Bars, IReadOnlyList<FundingPoint> BtcFunding, long FetchedAt, string Source);
public interface IStrategyDeskData { Task<DeskMarketData> LoadAsync(CancellationToken ct); }

public sealed class StrategyDeskOptions
{
    public bool Enabled { get; set; } = true;
    /// Primeiro dia do paper prospectivo (UTC). A decisão do fechamento anterior define a posição inicial.
    public string PaperStart { get; set; } = "2026-12-15";
    public double CapitalUsdt { get; set; } = 1000;
    public int CacheMinutes { get; set; } = 15;
    public void Validate() {
        if (!DateTime.TryParseExact(PaperStart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new InvalidOperationException("StrategyDesk:PaperStart deve ser yyyy-MM-dd.");
        if (CapitalUsdt is <= 0 or > 1_000_000) throw new InvalidOperationException("StrategyDesk:CapitalUsdt inválido.");
        if (CacheMinutes is < 1 or > 1440) throw new InvalidOperationException("StrategyDesk:CacheMinutes inválido.");
    }
}

public record DeskAgentReport(string Id, string Agent, string Name, string Family, string Market, string Entry, string Exit,
    DeskTarget Signal, string SignalDate, DeskMetrics? Paper, IReadOnlyList<DeskPoint> PaperCurve, IReadOnlyList<DeskTrade> PaperTrades,
    DeskMetrics? Development, DeskMetrics? Recent, string CutStatus);
public record DeskReport(string Version, string State, string? Error, string PaperStart, int PaperDays, double CapitalUsdt, double CostPerSidePct,
    string? DataAsOf, string Source, bool RealMoneyEnabled, IReadOnlyList<DeskAgentReport> Agents, DeskAgentReport? Benchmark, string[] Notes);

public sealed class StrategyDeskService(IStrategyDeskData data, StrategyDeskOptions options, TimeProvider clock)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private (DeskReport Report, DateTimeOffset At)? cached;
    public static readonly string[] Notes = [
        "Somente paper. Nenhuma ordem real ou de Testnet é enviada por estes agentes.",
        "Cada agente tem carteira virtual própria; os resultados não se somam como se fossem uma carteira única.",
        "Custos: 0,10% de taxa + 0,05% de slippage por lado (0,30% ida e volta). No carry, metade do capital fica em cada perna.",
        "Os números de 2018–2024 e 2025–2026 são históricos: as regras foram escolhidas hoje, com parâmetros de livro, sem otimização, mas quem escolheu já conhecia o passado.",
        "Diversificar entre regras sem vantagem comprovada reduz a oscilação, não cria lucro. Só o paper a partir da data de início conta como evidência nova.",
        "Regra de corte pré-registrada: depois de 90 dias de paper, agente com resultado líquido negativo e Sharpe negativo é marcado para corte."];

    public async Task<DeskReport> GetAsync(CancellationToken ct)
    {
        if (!options.Enabled) return Empty("Disabled", null);
        var now = clock.GetUtcNow();
        if (cached is { } c && now - c.At < TimeSpan.FromMinutes(options.CacheMinutes)) return c.Report;
        await gate.WaitAsync(ct);
        try {
            if (cached is { } again && now - again.At < TimeSpan.FromMinutes(options.CacheMinutes)) return again.Report;
            DeskReport report;
            try {
                var loaded = await data.LoadAsync(ct);
                report = Build(loaded, options, now.ToUnixTimeMilliseconds());
            } catch (Exception error) when (error is HttpRequestException or TradingValidationException or InvalidDataException or FormatException or TaskCanceledException && !ct.IsCancellationRequested) {
                report = Empty("DataUnavailable", "Não foi possível obter as velas diárias públicas da Binance. Nenhuma posição foi alterada.");
            }
            cached = (report, now);
            return report;
        } finally { gate.Release(); }
    }

    private DeskReport Empty(string state, string? error) => new(StrategyDesk.Version, state, error, options.PaperStart, 0, options.CapitalUsdt,
        StrategyDesk.CostPerSide * 100, null, "", false, [], null, Notes);

    public static DeskReport Build(DeskMarketData loaded, StrategyDeskOptions options, long now)
    {
        // Só velas fechadas entram na decisão.
        var bars = loaded.Bars.ToDictionary(x => x.Key, x => (IReadOnlyList<Candle>)x.Value.Where(b => b.CloseTime < now).ToList());
        var m = new DeskMarket(bars, loaded.BtcFunding.Where(f => f.Time < now).ToList());
        var last = m.Days.Length - 1;
        var start = m.IndexOn(options.PaperStart);
        var devFrom = m.IndexOn("2018-01-01"); var devTo = Math.Min(m.IndexOn("2025-01-01") - 1, last);
        var recentFrom = m.IndexOn("2025-01-01"); var recentTo = Math.Min(start - 1, last);
        var paperDays = Math.Max(0, last - start + 1);
        DeskAgentReport Report(DeskStrategy s) {
            DeskRun Run(int from, int to) => StrategyDesk.Simulate(s, m, from, to, options.CapitalUsdt);
            DeskMetrics? Period(int from, int to) => from >= 1 && from <= to && to <= last ? Run(from, to).Metrics : null;
            DeskRun? paper = paperDays > 0 && start >= 1 ? Run(start, last) : null;
            // Antes do primeiro dia de paper, o sinal exibido é a decisão do último fechamento, que valeria para o dia seguinte.
            var signal = paper?.Next ?? s.Decide(m, last, new(null, 0, 0));
            return new(s.Id, s.Agent, s.Name, s.Family, s.Market, s.Entry, s.Exit,
                signal, m.Date(last), paper?.Metrics, paper?.Curve ?? [], paper?.Trades.TakeLast(30).ToArray() ?? [],
                Period(devFrom, devTo), Period(recentFrom, recentTo), paper is null ? "AguardandoInicio" : StrategyDesk.CutStatus(paper.Metrics));
        }
        var agents = StrategyDesk.Agents.Select(Report).ToArray();
        return new(StrategyDesk.Version, paperDays > 0 ? "Running" : "WaitingStart", null, options.PaperStart, paperDays, options.CapitalUsdt,
            StrategyDesk.CostPerSide * 100, m.Date(last), loaded.Source, false, agents, Report(StrategyDesk.Benchmark), Notes);
    }
}
