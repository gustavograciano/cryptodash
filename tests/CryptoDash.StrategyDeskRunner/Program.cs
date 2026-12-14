using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using CryptoDash.Application.Trading;

// Uso: dotnet run --project tests/CryptoDash.StrategyDeskRunner -- <pasta com SYMBOL_1d.csv.gz>... --funding <BTCUSDT-funding.csv> [--out resultado.json]
// Lê velas diárias (ts,o,h,l,c,v) e funding da Binance (symbol,fundingTime,fundingRate,markPrice) e mede os 10 agentes da mesa.
var dirs = new List<string>(); string? fundingPath = null; string? output = null;
for (var k = 0; k < args.Length; k++) {
    if (args[k] == "--funding") fundingPath = args[++k]; else if (args[k] == "--out") output = args[++k]; else dirs.Add(args[k]);
}
var bars = new Dictionary<string, List<Candle>>();
foreach (var dir in dirs)
foreach (var file in Directory.GetFiles(dir, "*_1d.csv.gz")) {
    var symbol = Path.GetFileName(file).Split('_')[0];
    using var reader = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
    reader.ReadLine();
    var list = bars.TryGetValue(symbol, out var existing) ? existing : bars[symbol] = new();
    while (reader.ReadLine() is { } line) {
        var p = line.Split(','); var t = DateTimeOffset.Parse(p[0], CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();
        decimal D(int i) => decimal.Parse(p[i], CultureInfo.InvariantCulture);
        list.Add(new(t, t + DeskMarket.Day - 1, D(1), D(2), D(3), D(4), D(5)));
    }
}
var funding = new List<FundingPoint>();
if (fundingPath is not null)
    foreach (var line in File.ReadLines(fundingPath).Skip(1)) {
        var p = line.Replace("\"", "").Split(',');
        funding.Add(new(long.Parse(p[1], CultureInfo.InvariantCulture), decimal.Parse(p[2], CultureInfo.InvariantCulture)));
    }
var market = new DeskMarket(bars.ToDictionary(x => x.Key, x => (IReadOnlyList<Candle>)x.Value.DistinctBy(c => c.OpenTime).OrderBy(c => c.OpenTime).ToList()), funding);
var periods = new[] { ("2018-01-01", "2024-12-31"), ("2025-01-01", "2026-11-30") };
var result = new List<object>();
foreach (var (a, b) in periods) {
    var from = market.IndexOn(a); var to = Math.Min(market.IndexOn(b), market.Days.Length - 1);
    if (from >= market.Days.Length) continue;
    Console.WriteLine($"\n== {a} a {b} (capital 1000 USDT, custo {StrategyDesk.CostPerSide * 100:F2}% por lado)");
    Console.WriteLine($"{"agente",-10} {"estratégia",-40} {"retorno%",9} {"CAGR%",7} {"maxDD%",7} {"Sharpe",6} {"trades",6} {"acerto%",7} {"exposto%",8} {"custos",8}");
    foreach (var s in StrategyDesk.Agents.Append(null)) {
        var run = s is null ? StrategyDesk.BuyAndHold(market, from, to, 1000) : StrategyDesk.Simulate(s, market, from, to, 1000);
        var x = run.Metrics;
        Console.WriteLine($"{s?.Agent ?? "Ref.",-10} {s?.Name ?? "Comprar e segurar BTC",-40} {x.ReturnPct,9:F1} {x.CagrPct,7:F1} {x.MaxDrawdownPct,7:F1} {x.Sharpe,6:F2} {x.Trades,6} {x.WinRatePct,7:F1} {x.ExposurePct,8:F1} {x.CostsPaid,8:F1}");
        result.Add(new { period = $"{a}..{b}", id = s?.Id ?? "buy-and-hold", agent = s?.Agent ?? "Referência", metrics = x });
    }
}
if (output is not null) File.WriteAllText(output, JsonSerializer.Serialize(new { version = StrategyDesk.Version, costPerSide = StrategyDesk.CostPerSide, result }, new JsonSerializerOptions { WriteIndented = true }));
