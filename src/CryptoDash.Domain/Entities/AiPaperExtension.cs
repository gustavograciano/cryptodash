namespace CryptoDash.Domain.Entities;

// One immutable prospective extension per scenario; balances remain in the original wallet.
public sealed class AiPaperExtension
{
    public Guid WalletId { get; set; }
    public int UserId { get; set; }
    public long FrozenAt { get; set; }
    public long PreviousEndsAt { get; set; }
    public long EndsAt { get; set; }
    public string RulesJson { get; set; } = "";
    public string RulesHash { get; set; } = "";
    public string BaselineJson { get; set; } = "";
}
