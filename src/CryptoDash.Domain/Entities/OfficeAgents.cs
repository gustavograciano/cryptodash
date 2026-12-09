namespace CryptoDash.Domain.Entities;

public class OfficeAgentRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public Guid WalletId { get; set; }
    public Guid? CorrelationId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string ContextJson { get; set; } = "{}";
    public string TurnsJson { get; set; } = "[]";
    public string State { get; set; } = "Queued";
    public string? ActiveAgentId { get; set; }
    public string ExecutionGate { get; set; } = "AdvisoryOnly";
    public long CreatedAt { get; set; }
    public long? CompletedAt { get; set; }
    public long LeaseUntil { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
public class OfficeAgentCall
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public int UserId { get; set; }
    public int Sequence { get; set; }
    public string AgentId { get; set; } = "";
    public string DayUtc { get; set; } = "";
    public string State { get; set; } = "Reserved";
    public long ReservedMicros { get; set; }
    public long ActualMicros { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public long CreatedAt { get; set; }
    public string ProviderRequestId { get; set; } = "";
}
public class OfficeAgentBudget
{
    public string DayUtc { get; set; } = "";
    public long SpentMicros { get; set; }
    public long ReservedMicros { get; set; }
    public bool Halted { get; set; }
}
