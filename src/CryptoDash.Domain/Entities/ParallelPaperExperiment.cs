namespace CryptoDash.Domain.Entities;

public sealed class ParallelPaperExperiment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public Guid NovaWalletId { get; set; }
    public Guid LyraWalletId { get; set; }
    public Guid ParentWalletId { get; set; }
    public string ParentRulesHash { get; set; } = "";
    public long StartedAt { get; set; }
    public long EndsAt { get; set; }
    public string Protocol { get; set; } = "nova-lyra-split-v1";
}
public sealed class ParallelPaperOrderSlot
{
    public int UserId { get; set; }
    public string DayUtc { get; set; } = "";
    public int Slot { get; set; }
    public Guid IntentId { get; set; }
}
