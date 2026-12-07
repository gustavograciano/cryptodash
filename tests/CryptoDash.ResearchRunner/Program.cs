using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CryptoDash.Application.Trading;
using CryptoDash.Infrastructure.External.Binance;

var mode = args.FirstOrDefault() ?? "--verify";
var path = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.GetFullPath("docs/quant/research-report.json");
var root = Directory.GetParent(Path.GetDirectoryName(path)!)!.Parent!.FullName;
var protocolPath = Path.Combine(root, "docs/quant/RESEARCH-PROTOCOL-v1.md");
if (!File.Exists(protocolPath)) throw new InvalidOperationException("Execute na raiz e use um caminho sob docs/quant para o relatório.");
var protocol = File.ReadAllText(protocolPath).Replace("\r\n", "\n");
var protocolHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(protocol)));
var generatedAt = mode == "--verify" ? JsonSerializer.Deserialize<ResearchReport>(File.ReadAllBytes(path))!.GeneratedAt : DateTimeOffset.UtcNow;
var snapshot = ResearchSnapshot.Load();
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
var clock = System.Diagnostics.Stopwatch.StartNew();
var report = ResearchExperiment.Run(snapshot.Candles, snapshot.Dataset, protocolHash, generatedAt, Console.WriteLine, timeout.Token);
var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n";
var bytes = Encoding.UTF8.GetBytes(json); var hash = Convert.ToHexString(SHA256.HashData(bytes));
if (mode == "--write")
{
    File.WriteAllBytes(path, bytes); File.WriteAllText(Path.ChangeExtension(path, ".sha256"), hash + "\n", new UTF8Encoding(false));
}
else if (mode == "--verify")
{
    var expected = File.ReadAllBytes(path);
    if (!expected.SequenceEqual(bytes)) throw new InvalidOperationException("Resultado difere do snapshot publicado. Não sobrescreva nem altere critérios para fazê-lo passar.");
}
else throw new InvalidOperationException("Use --write ou --verify.");
foreach (var strategy in report.Strategies)
    Console.WriteLine($"{strategy.StrategyVersion}: {strategy.Verdict}; OOS={strategy.Development.ReturnPct}; trades={strategy.Development.ClosedTrades}; final={strategy.Holdout.ReturnPct}; adverse={strategy.AdverseCosts.ReturnPct}");
Console.WriteLine($"SHA256 {hash}; elapsed {clock.Elapsed.TotalSeconds:F1}s; real money disabled");
