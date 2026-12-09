namespace CryptoDash.Domain.Entities;

// Deliberately separate from replay/paper and the personal portfolio. No credentials here.
public class SpotTestnetSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int UserId { get; set; }
    public string KeyFingerprint { get; set; } = "";
    public Guid Version { get; set; } = Guid.NewGuid();
    public bool Paused { get; set; } = true;
    public string State { get; set; } = "Recovering";
    public string Reason { get; set; } = "Testnet: conciliação inicial pendente.";
    public string BaselineJson { get; set; } = "{}";
    public string BalancesJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReconciledAt { get; set; }
    public List<SpotTestnetOrder> Orders { get; set; } = new();
}

public class SpotTestnetOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string ClientOrderId { get; set; } = "cdt" + Guid.NewGuid().ToString("N");
    public long? ExchangeOrderId { get; set; }
    public string Side { get; set; } = "BUY";
    public string Type { get; set; } = "LIMIT";
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public decimal StopPrice { get; set; }
    public decimal ReferencePrice { get; set; }
    public decimal ReservedQuote { get; set; }
    public string RiskSnapshotJson { get; set; } = "{}";
    public decimal ExecutedQuantity { get; set; }
    public string Status { get; set; } = "Prepared";
    public string Reason { get; set; } = "Intenção persistida; ainda não enviada.";
    public bool CancelRequested { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<SpotTestnetTrade> Trades { get; set; } = new();
}

public class SpotTestnetTrade
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid SessionId { get; set; }
    public long ExchangeTradeId { get; set; }
    public long Time { get; set; }
    public decimal Price { get; set; }
    public decimal Quantity { get; set; }
    public decimal QuoteQuantity { get; set; }
    public decimal Commission { get; set; }
    public string CommissionAsset { get; set; } = "";
    public string Source { get; set; } = "REST";
}
