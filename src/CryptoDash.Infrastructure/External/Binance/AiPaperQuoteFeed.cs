using System.Globalization;
using System.Text.Json;
using CryptoDash.Application.Trading;

namespace CryptoDash.Infrastructure.External.Binance;

// Historical seed/mark quote only, never a fill. BTCBRL fills require full public depth via BookExecution.
// Only public, fixed-origin GETs. This client has no account or order capability.
public sealed class AiPaperQuoteFeed(HttpClient http, TimeProvider clock) : IAiPaperQuoteFeed
{
    public async Task<AiPaperQuote> QuoteAsync(CancellationToken ct)
    {
        async Task<JsonDocument> Read(string path) {
            using var response = await http.GetAsync("https://data-api.binance.vision/api/v3/" + path, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream(); var bytes = new byte[4096]; int n;
            while ((n = await stream.ReadAsync(bytes, ct)) > 0) { if (buffer.Length + n > 131072) throw new InvalidDataException("Metadados públicos excederam o limite."); buffer.Write(bytes, 0, n); }
            return JsonDocument.Parse(buffer.ToArray());
        }
        using var info = await Read("exchangeInfo?symbol=BTCBRL");
        var symbol = info.RootElement.GetProperty("symbols").EnumerateArray().Single();
        if (symbol.GetProperty("symbol").GetString() != "BTCBRL" || symbol.GetProperty("status").GetString() != "TRADING" ||
            symbol.GetProperty("baseAsset").GetString() != "BTC" || symbol.GetProperty("quoteAsset").GetString() != "BRL")
            throw new TradingValidationException("Mercado público BTCBRL indisponível.");
        var filters = symbol.GetProperty("filters").EnumerateArray().ToArray();
        decimal Filter(string type, string field) => decimal.Parse(filters.Single(x => x.GetProperty("filterType").GetString() == type).GetProperty(field).GetString()!, CultureInfo.InvariantCulture);
        using var book = await Read("ticker/bookTicker?symbol=BTCBRL");
        var root = book.RootElement;
        if (root.GetProperty("symbol").GetString() != "BTCBRL") throw new InvalidDataException("Par público incorreto.");
        var bid = decimal.Parse(root.GetProperty("bidPrice").GetString()!, CultureInfo.InvariantCulture);
        var ask = decimal.Parse(root.GetProperty("askPrice").GetString()!, CultureInfo.InvariantCulture);
        if (bid <= 0 || ask < bid || ask / bid > 1.01m) throw new TradingValidationException("Cotação BTCBRL inválida ou spread excessivo.");
        return new(bid, ask, Filter("LOT_SIZE", "stepSize"), Filter("PRICE_FILTER", "tickSize"), Filter("NOTIONAL", "minNotional"),
            clock.GetUtcNow().ToUnixTimeMilliseconds(), "https://data-api.binance.vision/api/v3/ticker/bookTicker?symbol=BTCBRL");
    }
}
