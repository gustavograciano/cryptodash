using System.Text.RegularExpressions;

namespace CryptoDash.Application.Trading;

// Deterministic routing, not sentiment, verification or a trading signal.
public static class OfficeCryptoNews
{
    public const string Version = "crypto-news-v1";
    public const int MaxItemsPerCall = 8;
    public const long EditorialRetentionMs = 48 * 60 * 60 * 1000L;
    public static readonly string[] EditorialSources = ["coindesk", "cointelegraph", "decrypt", "bitcoin-magazine"];
    private static bool Has(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    public static string[] Topics(string source, string title, string excerpt) {
        var text = title + " " + excerpt; var topics = new List<string>();
        if (Has(text, @"\b(bitcoin|btc|satoshi|lightning)\b")) topics.Add("Bitcoin");
        if (Has(text, @"\b(ethereum|ether|eth)\b")) topics.Add("Ethereum");
        if (Has(text, @"\b(crypto\w*|blockchain|stablecoins?|tokeni[sz]ation|defi|web3|binance|coinbase|solana|xrp)\b")) topics.Add("Crypto");
        if (source == "fed" || Has(text, @"\b(federal reserve|fed|interest rates?|inflation|monetary|treasur\w*|macroeconomic)\b")) topics.Add("Macro");
        if (source == "sec" || Has(text, @"\b(sec|cftc|regulat\w*|lawsuit|legislation|court|lawmakers?|etfs?|enforcement)\b")) topics.Add("Regulation");
        if (Has(text, @"\b(hack\w*|exploit\w*|secur\w*|vulnerab\w*|quantum|attack\w*)\b")) topics.Add("Security");
        if (source == "coinbase-status" || Has(text, @"\b(binance|coinbase|exchanges?|outage|deposits?|withdrawals?|wallets?|network|protocol)\b")) topics.Add("Infrastructure");
        if (Has(text, @"\b(prices?|markets?|trading|liquidat\w*|volatility|rall\w*|selloff|sell-off|flows?|inflows?|outflows?)\b")) topics.Add("Market");
        return topics.ToArray();
    }
    public static bool RelevantEditorial(string source, string title, string excerpt, IEnumerable<string> categories) {
        if (!EditorialSources.Contains(source)) return true;
        if (categories.Any(c => Has(c, @"\b(sponsored|advertorial|press releases?|paid content|partner content)\b")) ||
            Has(title, @"^\s*(sponsored|press release|advertorial)\b")) return false;
        return Topics(source, title, excerpt).Any(t => t is "Bitcoin" or "Ethereum" or "Crypto");
    }
    public static OfficeSpecialty ExpandProfile(string agent, OfficeSpecialty profile) {
        string[] media = agent is "macro" or "nomos" or "relay" ? EditorialSources.Where(s => s != "bitcoin-magazine").ToArray() : EditorialSources;
        if (agent is not ("orion" or "aegis" or "nova" or "lyra" or "macro" or "nomos" or "relay" or "bit")) return profile;
        var mandate = agent switch {
            "bit" => "Acompanhar Bitcoin Core e notícias sobre Bitcoin, distinguindo publicação do projeto de relato jornalístico sobre protocolo e segurança.",
            "relay" => "Acompanhar status Coinbase e relatos sobre infraestrutura de corretoras; separar notícia, situação da Coinbase e saúde do feed Binance.",
            _ => profile.Mandate
        };
        return profile with { Mandate = mandate, Sources = profile.Sources.Concat(media).Distinct().ToArray() };
    }
    private static bool InScope(OfficeNewsItem item, string? agent) {
        if (!EditorialSources.Contains(item.SourceId)) return true;
        var topics = item.Topics ?? Topics(item.SourceId, item.Title, item.Excerpt);
        return agent switch {
            "bit" => topics.Contains("Bitcoin"),
            "macro" => topics.Intersect(["Macro", "Bitcoin", "Market"]).Any(),
            "nomos" => topics.Contains("Regulation"),
            "relay" => topics.Intersect(["Security", "Infrastructure"]).Any(),
            _ => true
        };
    }
    private static int Rank(OfficeNewsItem item) {
        var tags = item.Topics ?? Topics(item.SourceId, item.Title, item.Excerpt);
        return (tags.Contains("Bitcoin") ? 100 : tags.Any(t => t is "Ethereum" or "Crypto") ? 40 : 0) +
            (tags.Any(t => t is "Security" or "Regulation" or "Market") ? 10 : 0);
    }
    private static string TitleKey(string title) => Regex.Replace(title.ToLowerInvariant(), @"[^\p{L}\p{N}]+", "", RegexOptions.NonBacktracking);
    public static IReadOnlyList<OfficeNewsItem> Select(IEnumerable<OfficeNewsItem> items, long now, string? agent = null, string[]? sources = null, int take = MaxItemsPerCall) {
        var candidates = items.Where(i => i.PublishedAt <= now && i.ExpiresAt > now && i.FetchedAt <= now + 5000 && i.FetchedAt + 600000 >= now &&
            (!EditorialSources.Contains(i.SourceId) || i.PublishedAt + EditorialRetentionMs > now) &&
            (sources is null || sources.Contains(i.SourceId)) && InScope(i, agent))
            .OrderByDescending(Rank).ThenByDescending(i => i.PublishedAt).ThenBy(i => i.Id, StringComparer.Ordinal)
            .DistinctBy(i => i.Url).DistinctBy(i => TitleKey(i.Title)).ToArray();
        // One per source first; then a second item per source, always bounded.
        return candidates.GroupBy(i => i.SourceId).Select(g => g.First())
            .Concat(candidates.GroupBy(i => i.SourceId).SelectMany(g => g.Skip(1).Take(1)))
            .Take(take).ToArray();
    }
    public static IReadOnlyList<OfficeNewsItem> Snapshot(IEnumerable<OfficeNewsItem> items, long now) => Select(items, now, take: 16);
}
