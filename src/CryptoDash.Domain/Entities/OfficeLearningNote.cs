namespace CryptoDash.Domain.Entities;

public sealed class OfficeLearningNote
{
    public Guid Id { get; set; }
    public int UserId { get; set; }
    public Guid RunId { get; set; }
    public Guid WalletId { get; set; }
    public string AgentId { get; set; } = "";
    public long CreatedAt { get; set; }
    public string Environment { get; set; } = "";
    public string Symbol { get; set; } = "";
    public string StrategyVersion { get; set; } = "";
    public string DatasetId { get; set; } = "";
    public string AnalysisJson { get; set; } = "{}";
    public string State { get; set; } = "Pending";
    public decimal? MarketReturnPct { get; set; }
    public bool? DirectionMatched { get; set; }
    public long? AnchorCloseTime { get; set; }
    public long? ReviewedAt { get; set; }
    public string ReviewNote { get; set; } = "Aguardando observação futura; interpretação da IA não verificada.";
}
