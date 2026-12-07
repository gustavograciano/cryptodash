using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using CryptoDash.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CryptoDash.Infrastructure.External;

public sealed class OfficeKnowledge(HttpClient http, AppDbContext db, OfficeKnowledgeOptions options, OfficeAgentClock clock) : IOfficeKnowledge
{
    public record Feed(string Id, string Name, string Url, string Kind = "Official");
    public static readonly Feed[] Feeds = [
        new("fed", "Federal Reserve · comunicados", "https://www.federalreserve.gov/feeds/press_all.xml"),
        new("sec", "SEC · comunicados", "https://www.sec.gov/news/pressreleases.rss"),
        new("bitcoin-core", "Bitcoin Core · publicações", "https://bitcoincore.org/en/rss.xml"),
        new("coinbase-status", "Coinbase · incidentes e manutenção", "https://status.coinbase.com/history.atom"),
        new("coindesk", "CoinDesk · Bitcoin e mercado cripto", "https://www.coindesk.com/arc/outboundfeeds/rss/", "Editorial"),
        new("cointelegraph", "Cointelegraph · notícias cripto", "https://cointelegraph.com/rss", "Editorial"),
        new("decrypt", "Decrypt · notícias cripto", "https://decrypt.co/feed", "Editorial"),
        new("bitcoin-magazine", "Bitcoin Magazine · Bitcoin", "https://bitcoinmagazine.com/feed", "Editorial")];
    public const int MaxBytes = 1024 * 1024;
    public const long RetentionMs = 7 * 24 * 60 * 60 * 1000L;
    public async Task<OfficeKnowledgeSnapshot> GetAsync(CancellationToken ct)
    {
        if (!options.Enabled) return OfficeKnowledgeSnapshot.Empty(clock.Now);
        var rows = await db.Set<OfficeNewsFeed>().AsNoTracking().ToListAsync(ct); var now = clock.Now;
        var sources = new List<OfficeNewsSource>(); var items = new List<OfficeNewsItem>();
        foreach (var feed in Feeds) {
            var row = rows.SingleOrDefault(x => x.Id == feed.Id);
            var state = row is null ? "NeverFetched" : row.State == "Ready" && now - row.CheckedAt > 600000 ? "Stale" : row.State;
            var available = state == "Ready" ? Read(row!.ItemsJson).Where(x => x.ExpiresAt > now && x.PublishedAt <= now && x.FetchedAt + 600000 >= now).ToList() : [];
            sources.Add(new(feed.Id, feed.Name, feed.Url, state, row?.CheckedAt, row?.SucceededAt, available.Count, feed.Kind));
            items.AddRange(available);
        }
        return new(true, now, 120, 600, sources, items.OrderByDescending(x => x.PublishedAt).ToList());
    }
    public async Task RefreshAsync(CancellationToken ct)
    {
        if (!options.Enabled) return;
        foreach (var feed in Feeds) {
            var row = await db.Set<OfficeNewsFeed>().SingleOrDefaultAsync(x => x.Id == feed.Id, ct);
            if (row is not null && clock.Now - row.CheckedAt < 120000) continue;
            if (row is null) { row = new() { Id = feed.Id }; db.Add(row); }
            var now = clock.Now;
            try {
                using var request = new HttpRequestMessage(HttpMethod.Get, feed.Url);
                if (System.Net.Http.Headers.EntityTagHeaderValue.TryParse(row.ETag, out var etag)) request.Headers.IfNoneMatch.Add(etag);
                if (DateTimeOffset.TryParse(row.LastModified, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var modified)) request.Headers.IfModifiedSince = modified;
                request.Headers.UserAgent.ParseAdd("CriptoDash/1.0 (+https://github.com/gustavograciano/cryptodash)");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode == HttpStatusCode.NotModified && row.SucceededAt is not null) {
                    row.ItemsJson = JsonSerializer.Serialize(Read(row.ItemsJson).Where(x => x.ExpiresAt > now).Select(x => x with { FetchedAt = now }));
                    row.State = "Ready"; row.CheckedAt = now; row.SucceededAt = now; await db.SaveChangesAsync(ct); continue;
                }
                if (!response.IsSuccessStatusCode) throw new HttpRequestException("Feed unavailable");
                if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("Feed too large");
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token); using var buffer = new MemoryStream();
                var chunk = new byte[8192]; int n;
                while ((n = await stream.ReadAsync(chunk, timeout.Token)) > 0) { if (buffer.Length + n > MaxBytes) throw new InvalidDataException("Feed too large"); buffer.Write(chunk, 0, n); }
                var fresh = Parse(feed, buffer.ToArray(), now);
                // Keep a small dated memory, deduplicated by canonical URL. Missing items expire normally.
                row.ItemsJson = JsonSerializer.Serialize(fresh.Concat(Read(row.ItemsJson)).Where(x => x.ExpiresAt > now)
                    .DistinctBy(x => x.Url).OrderByDescending(x => x.PublishedAt).Take(32));
                row.State = "Ready"; row.SucceededAt = now;
                var tag = response.Headers.ETag?.ToString(); row.ETag = tag?.Length <= 200 ? tag : null;
                row.LastModified = response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture);
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or XmlException or InvalidDataException or FormatException) {
                row.State = "Unavailable"; // Never treat old items as fresh after a failed fetch.
            }
            row.CheckedAt = now; await db.SaveChangesAsync(ct);
        }
    }
    private static List<OfficeNewsItem> Read(string json) => JsonSerializer.Deserialize<List<OfficeNewsItem>>(json) ?? [];
    public static IReadOnlyList<OfficeNewsItem> Parse(Feed feed, byte[] data, long now)
    {
        if (!Feeds.Contains(feed) || data.Length > MaxBytes) throw new InvalidDataException("Unknown source or oversized feed");
        using var stream = new MemoryStream(data);
        using var reader = XmlReader.Create(stream, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes });
        var xml = XDocument.Load(reader);
        if (xml.Root?.Name.LocalName is not ("rss" or "feed")) throw new InvalidDataException("Unknown feed format");
        var result = new List<OfficeNewsItem>(); var host = new Uri(feed.Url).Host;
        foreach (var item in xml.Descendants().Where(x => x.Name.LocalName is "item" or "entry").Take(100)) {
            string Value(string key) => item.Elements().FirstOrDefault(x => x.Name.LocalName == key)?.Value.Trim() ?? "";
            var title = WebUtility.HtmlDecode(Value("title"));
            title = string.Join(' ', new string(title.Where(c => !char.IsControl(c) || char.IsWhiteSpace(c)).ToArray()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            // Bounded title and feed excerpt only; never download linked pages or treat content as instructions.
            if (title.Length == 0 || title.Contains('<') || title.Contains('>')) continue;
            title = string.Join(' ', title.Split(' ').Take(25)); if (title.Length > 180) title = title[..180];
            var link = item.Elements().FirstOrDefault(x => x.Name.LocalName == "link" && ((string?)x.Attribute("rel") is null or "alternate"));
            var url = (string?)link?.Attribute("href") ?? link?.Value.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != host || !uri.IsDefaultPort || uri.UserInfo != "" || uri.AbsoluteUri.Length > 1200) continue;
            var date = Value("pubDate"); if (date == "") date = Value("updated");
            if (!DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var published)) continue;
            var at = published.ToUnixTimeMilliseconds(); if (at > now || at + RetentionMs <= now) continue;
            var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(part => { var key = Uri.UnescapeDataString(part.Split('=')[0]);
                    return !key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) && !new[] { "fbclid", "gclid" }.Contains(key, StringComparer.OrdinalIgnoreCase); });
            var canonical = new UriBuilder(uri) { Fragment = "", Query = string.Join('&', query.Order(StringComparer.Ordinal)) }.Uri.AbsoluteUri;
            var rawExcerpt = Value("description"); if (rawExcerpt == "") rawExcerpt = Value("content");
            rawExcerpt = rawExcerpt[..Math.Min(rawExcerpt.Length, 12000)];
            rawExcerpt = System.Text.RegularExpressions.Regex.Replace(rawExcerpt, "<[^>]*>", " ", System.Text.RegularExpressions.RegexOptions.NonBacktracking);
            var excerpt = WebUtility.HtmlDecode(rawExcerpt);
            excerpt = string.Join(' ', new string(excerpt.Where(c => !char.IsControl(c) || char.IsWhiteSpace(c)).ToArray()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            excerpt = string.Join(' ', excerpt.Split(' ').Take(150)); if (excerpt.Length > 1000) excerpt = excerpt[..1000];
            if (!OfficeCryptoNews.RelevantEditorial(feed.Id, title, excerpt, item.Elements().Where(x => x.Name.LocalName == "category").Select(x => x.Value))) continue;
            // Editorial reports are shorter, dated context. No article-body downloads.
            if (feed.Kind == "Editorial") { excerpt = string.Join(' ', excerpt.Split(' ').Take(90)); if (excerpt.Length > 600) excerpt = excerpt[..600]; }
            var retention = feed.Kind == "Editorial" ? OfficeCryptoNews.EditorialRetentionMs : RetentionMs;
            if (at + retention <= now) continue;
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{feed.Id}/{canonical}/{at}/{title}/{excerpt}")))[..24];
            result.Add(new(id, feed.Id, title, canonical, at, now, at + retention, excerpt, feed.Kind, OfficeCryptoNews.Topics(feed.Id, title, excerpt)));
        }
        return result.DistinctBy(x => x.Url).OrderByDescending(x => x.PublishedAt).Take(16).ToList();
    }
}
