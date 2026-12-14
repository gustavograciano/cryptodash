using CryptoDash.Application.Trading.B3;

namespace CryptoDash.Infrastructure.External.B3;

// Lê as barras de 1 minuto gravadas pelo coletor MT5 (tools/b3-coletor) em {DataDirectory}/{WIN|WDO}_M1.csv.
// Somente leitura de arquivo local: nenhuma conexão com corretora sai da API.
public sealed class B3CsvBarSource(B3FloorOptions options) : IB3BarSource
{
    public const long MaxBytes = 512L * 1024 * 1024;

    public async Task<B3Series?> LoadAsync(string symbol, CancellationToken ct)
    {
        var dir = Path.GetFullPath(options.DataDirectory);
        var path = Path.Combine(dir, $"{symbol}_M1.csv");
        if (!File.Exists(path)) return null;
        var info = new FileInfo(path);
        if (info.Length > MaxBytes) throw new InvalidDataException($"{info.Name} passa de {MaxBytes / 1024 / 1024} MB.");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, useAsync: true);
        using var reader = new StreamReader(stream);
        var text = await reader.ReadToEndAsync(ct);
        var bars = B3BarCsv.Parse(new StringReader(text));
        return new B3Series(symbol, bars, $"MT5 via coletor · {info.Name} · atualizado {info.LastWriteTime:dd/MM HH:mm}");
    }
}
