using CryptoDash.Application.Trading;
using CryptoDash.Domain.Entities;
using Microsoft.Data.Sqlite;
using System.Data.Common;

namespace CryptoDash.Infrastructure.Persistence;

// A sidecar owns its own trading DB. Only these reservations and the pre-existing
// global budget row live beside the frozen runtime; its binaries/ledgers stay untouched.
public sealed class SharedOfficeBudget : ISharedOfficeBudget, IParallelPaperParent
{
    private readonly string connectionString;
    private readonly SemaphoreSlim schema = new(1,1);
    private bool ready;
    public SharedOfficeBudget(string connectionString) {
        var builder = new SqliteConnectionStringBuilder(connectionString) { Mode = SqliteOpenMode.ReadWrite, DefaultTimeout = 15 };
        if (string.IsNullOrWhiteSpace(builder.DataSource) || builder.DataSource == ":memory:") throw new InvalidOperationException("Banco de orçamento compartilhado existente é obrigatório.");
        this.connectionString = builder.ToString();
    }
    private async Task<SqliteConnection> OpenAsync(CancellationToken ct) {
        var c = new SqliteConnection(connectionString); await c.OpenAsync(ct);
        try {
            if (!ready) {
                await schema.WaitAsync(ct);
                try {
                    if (!ready) {
                        using var check=c.CreateCommand();check.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='office_agent_budgets'";
                        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) != 1) throw new InvalidOperationException("Orçamento original ausente; não criar teto independente.");
                        using var create=c.CreateCommand(); create.CommandText="""
                            CREATE TABLE IF NOT EXISTS parallel_agent_reservations (
                                id TEXT PRIMARY KEY, wallet_id TEXT NOT NULL, user_id INTEGER NOT NULL, day_utc TEXT NOT NULL,
                                created_at INTEGER NOT NULL, reserved_micros INTEGER NOT NULL, actual_micros INTEGER NOT NULL DEFAULT 0,
                                state TEXT NOT NULL, CHECK(reserved_micros >= 0), CHECK(actual_micros >= 0));
                            CREATE INDEX IF NOT EXISTS ix_parallel_reservations_scope ON parallel_agent_reservations(user_id,wallet_id,created_at);
                            """;
                        await create.ExecuteNonQueryAsync(ct);ready=true;
                    }
                } finally { schema.Release(); }
            }
            return c;
        } catch { await c.DisposeAsync(); throw; }
    }
    private static SqliteCommand Command(SqliteConnection c, string sql, SqliteTransaction? tx = null, params (string Key,object Value)[] values) {
        var command=c.CreateCommand();command.CommandText=sql;command.Transaction=tx;
        foreach(var (key,value) in values) command.Parameters.AddWithValue(key,value);
        return command;
    }
    public async Task<OfficeAgentBudget> BudgetAsync(string day, CancellationToken ct) {
        await using var c=await OpenAsync(ct);using var q=Command(c,"SELECT spent_micros,reserved_micros,halted FROM office_agent_budgets WHERE day_utc=$day",null,("$day",day));
        await using var r=await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(){DayUtc=day,SpentMicros=r.GetInt64(0),ReservedMicros=r.GetInt64(1),Halted=r.GetBoolean(2)} : new(){DayUtc=day};
    }
    public async Task<bool> ReserveAsync(OfficeAgentCall call, Guid walletId, long limit, CancellationToken ct) {
        var digest=walletId==DailyDigestPolicy.ExperimentId && call.AgentId=="daily-digest" && call.UserId==1 && call.ReservedMicros==DailyDigestPolicy.EnvelopeMicros;
        if (limit is <=0 or >10000000 || !digest && call.ReservedMicros != OfficeAgentPolicy.MaxCallMicros || call.DayUtc != OfficeAgentPolicy.Day(call.CreatedAt))
            throw new TradingValidationException("Reserva compartilhada fora do envelope congelado.");
        if (DateTimeOffset.FromUnixTimeMilliseconds(call.CreatedAt).TimeOfDay > TimeSpan.FromHours(24)-TimeSpan.FromMinutes(1)) return false;
        await using var c=await OpenAsync(ct);await using var tx=(SqliteTransaction)await c.BeginTransactionAsync(ct);
        if(digest) {
            using var once=Command(c,"SELECT COUNT(*) FROM parallel_agent_reservations WHERE wallet_id=$wallet AND day_utc=$day",tx,("$wallet",DailyDigestPolicy.ExperimentId.ToString()),("$day",call.DayUtc));
            if(Convert.ToInt32(await once.ExecuteScalarAsync(ct))!=0)return false;
        }
        using(var q=Command(c,"SELECT COUNT(*) FROM parallel_agent_reservations WHERE id=$id",tx,("$id",call.Id.ToString())))
            if(Convert.ToInt32(await q.ExecuteScalarAsync(ct))!=0)return false;
        using(var q=Command(c,"INSERT INTO office_agent_budgets(day_utc,spent_micros,reserved_micros,halted) VALUES($day,0,0,0) ON CONFLICT(day_utc) DO NOTHING",tx,("$day",call.DayUtc)))await q.ExecuteNonQueryAsync(ct);
        using(var q=Command(c,"UPDATE office_agent_budgets SET reserved_micros=reserved_micros+$amount WHERE day_utc=$day AND halted=0 AND spent_micros+reserved_micros+$amount<=$limit",tx,
            ("$amount",call.ReservedMicros),("$day",call.DayUtc),("$limit",limit)))if(await q.ExecuteNonQueryAsync(ct)!=1)return false;
        using(var q=Command(c,"INSERT INTO parallel_agent_reservations(id,wallet_id,user_id,day_utc,created_at,reserved_micros,state) VALUES($id,$wallet,$user,$day,$at,$amount,'Reserved')",tx,
            ("$id",call.Id.ToString()),("$wallet",walletId.ToString()),("$user",call.UserId),("$day",call.DayUtc),("$at",call.CreatedAt),("$amount",call.ReservedMicros)))await q.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);return true;
    }
    public async Task SentAsync(Guid callId, CancellationToken ct) {
        await using var c=await OpenAsync(ct);using var q=Command(c,"UPDATE parallel_agent_reservations SET state='Sent' WHERE id=$id AND state='Reserved'",null,("$id",callId.ToString()));await q.ExecuteNonQueryAsync(ct);
    }
    public async Task UnknownAsync(Guid callId, CancellationToken ct) {
        await using var c=await OpenAsync(ct);using var q=Command(c,"UPDATE parallel_agent_reservations SET state='Unknown' WHERE id=$id AND state IN ('Reserved','Sent')",null,("$id",callId.ToString()));await q.ExecuteNonQueryAsync(ct);
    }
    public async Task SettleAsync(OfficeAgentCall call, long cost, string state, bool violation, CancellationToken ct) {
        if(cost<0 || cost>call.ReservedMicros && !violation || state is not ("Succeeded" or "Rejected" or "BudgetReview"))throw new TradingValidationException("Liquidação compartilhada inválida.");
        await using var c=await OpenAsync(ct);await using var tx=(SqliteTransaction)await c.BeginTransactionAsync(ct);
        using(var q=Command(c,"UPDATE parallel_agent_reservations SET actual_micros=$cost,state=$state WHERE id=$id AND day_utc=$day AND reserved_micros=$amount AND state='Sent'",tx,
            ("$cost",cost),("$state",state),("$id",call.Id.ToString()),("$day",call.DayUtc),("$amount",call.ReservedMicros))) {
            if(await q.ExecuteNonQueryAsync(ct)==1) {
                using var update=Command(c,"UPDATE office_agent_budgets SET reserved_micros=reserved_micros-$amount,spent_micros=spent_micros+$cost,halted=MAX(halted,$halt) WHERE day_utc=$day AND reserved_micros>=$amount",tx,
                    ("$amount",call.ReservedMicros),("$cost",cost),("$halt",violation?1:0),("$day",call.DayUtc));
                if(await update.ExecuteNonQueryAsync(ct)!=1)throw new InvalidOperationException("Reserva global não conciliada; liquidação recusada.");
            } else {
                using var check=Command(c,"SELECT COUNT(*) FROM parallel_agent_reservations WHERE id=$id AND state=$state AND actual_micros=$cost",tx,
                    ("$id",call.Id.ToString()),("$state",state),("$cost",cost));
                if(Convert.ToInt32(await check.ExecuteScalarAsync(ct))!=1)throw new TradingConflictException("Chamada compartilhada não está apta a liquidar.");
            }
        }
        await tx.CommitAsync(ct);
    }
    public async Task<AiPaperAiCosts> CostsAsync(int userId, Guid walletId, long fromTime, long until, CancellationToken ct) {
        await using var c=await OpenAsync(ct);using var q=Command(c,"SELECT actual_micros,reserved_micros,state FROM parallel_agent_reservations WHERE user_id=$user AND wallet_id=$wallet AND created_at>=$from AND created_at<=$until",null,
            ("$user",userId),("$wallet",walletId.ToString()),("$from",fromTime),("$until",until));
        decimal actual=0,unknown=0;int count=0;await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct)) {actual+=r.GetInt64(0);if(r.GetString(2) is "Reserved" or "Sent" or "Unknown") {unknown+=Math.Max(0,r.GetInt64(1)-r.GetInt64(0));count++;}}
        return new(actual/1000000m,unknown/1000000m,count);
    }
    public async Task<ParallelPaperAnchor> AnchorAsync(int userId, Guid walletId, CancellationToken ct) {
        await using var c=await OpenAsync(ct);using var q=Command(c,"SELECT s.ends_at,e.rules_hash,e.rules_json FROM ai_paper_scenarios s JOIN ai_paper_extensions e ON e.wallet_id=s.wallet_id WHERE s.user_id=$user AND UPPER(s.wallet_id)=UPPER($wallet) AND s.idempotency_key='brl-1500-v1'",null,
            ("$user",userId),("$wallet",walletId.ToString()));await using var r=await q.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct))throw new TradingValidationException("Teste original congelado não encontrado; não criar ou alterar o original.");
        var hash=r.GetString(1);if(hash!=AiPaperFrozenProfile.Hash(r.GetString(2)))throw new TradingValidationException("Hash do congelamento original divergente.");
        return new(walletId,r.GetInt64(0),hash);
    }
}
