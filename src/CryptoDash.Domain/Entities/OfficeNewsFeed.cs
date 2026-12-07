namespace CryptoDash.Domain.Entities;

// Only public source metadata and bounded headlines; no user or credential data.
public sealed class OfficeNewsFeed
{
    public string Id { get; set; } = "";
    public long CheckedAt { get; set; }
    public long? SucceededAt { get; set; }
    public string State { get; set; } = "NeverFetched";
    public string ItemsJson { get; set; } = "[]";
    public string? ETag { get; set; }
    public string? LastModified { get; set; }
}
