namespace CryptoDash.Domain.Entities;

public sealed class AiPaperScenario
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public Guid AccountId { get; set; }
    public Guid WalletId { get; set; }
    public string Name { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string PolicyVersion { get; set; } = "";
    public long StartedAt { get; set; }
    public long EndsAt { get; set; }
    public string LocalDate { get; set; } = "";
    public decimal InitialBtcBrl { get; set; }
    public decimal InitialCashBrl { get; set; }
    public decimal SeedPrice { get; set; }
    public decimal SeedQuantity { get; set; }
    public string SeedQuoteJson { get; set; } = "{}";
    public long LastMarkAt { get; set; }
    public decimal LastEquityBrl { get; set; }
    public decimal LastPriceBrl { get; set; }
}
public sealed class AiPaperIntent
{
    public Guid Id { get; set; } // Office run id: durable idempotency boundary.
    public int UserId { get; set; }
    public Guid WalletId { get; set; }
    public long CreatedAt { get; set; }
    public string RequestedAction { get; set; } = "HOLD";
    public string State { get; set; } = "Hold";
    public string Reason { get; set; } = "";
    public Guid? DecisionId { get; set; }
    public string EvidenceJson { get; set; } = "{}";
}
