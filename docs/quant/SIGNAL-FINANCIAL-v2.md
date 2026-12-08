# Paper v2: signal and financial veto

The [preregistered protocol](SIGNAL-FINANCIAL-v2-PROTOCOL.md) fixes the scope and acceptance conditions. This version changes decision plumbing, not strategy parameters or profitability criteria.

## Decision flow

Closed 15m candle → own sleeve's technical candidate → model's cited news/memory interpretation → backend-derived strategy action → Aegis and application validation → deterministic financial gate → next-event paper execution.

On criterion-bearing v2 calls the model supplies only its narrative, references and news/memory effects. The backend derives direction, criterion reason and the matching assessment/proposal. Injected legacy action/proposal fields are rejected. Evidence IDs are derived from validated news citations rather than a second free model list. News conflict, adverse reviewed memory, missing memory/news, Aegis, stale feed/source/candle, freeze mismatch and all monetary controls still block as before. No paid repair retry is introduced.

`TradingEngine.PreviewAiPaper` creates no orders, reserves no funds and does not update high-water. Entry sizing is shared with replay and actual authorization. `ExposureBelowMinimum`, `CashBelowMinimum` and `QuantityBelowMinimum` distinguish the formerly generic minimum/saldo refusal. A preview is not an execution guarantee: the applier rechecks current data and concurrency before committing an intent.

The v2 page shows current BUY/SELL financial previews and a persisted trace for each meeting: technical candidate, strategy action, financial gate and application result. A financial veto preserves the strategy candidate. If another validation rejects the meeting, its application reason stays visible even when the financial check alone would allow it.

## Separate local runtime

- API: `http://127.0.0.1:5082/api/v1`.
- Page: `http://127.0.0.1:8089/trading/signal-financial`.
- Trading database: `%USERPROFILE%/backup-config-local/cryptodash-signal-financial-v2.db`.
- Published runtime directory: `%LOCALAPPDATA%/CriptoDashDemo/signal-financial-v2`.
- Existing original and split-v1 continue on 5080/5081 and frontend 8088; do not publish over them or migrate their trading databases.

Publish the API into the new runtime's `api/` directory. Build frontend with `VITE_API_URL=http://127.0.0.1:5082/api/v1` and copy `frontend/dist/` into its `web/`. Keep launcher/server copies in that runtime so the temporary development clone can be removed.

Start API with `scripts/start-parallel-local.py --protocol nova-lyra-split-v2 --runtime-root <new-runtime> --commit <published-40-character-sha> --parent-wallet <original-wallet-id>`. Serve the new static build with `scripts/serve-local-spa.py --web-root <new-runtime>/web`. On Windows launch background helpers hidden. The existing local demo credentials and Anthropic key are loaded locally; never commit or print them.

Authenticated `POST /api/v1/trading/parallel-paper` on **5082** activates both fresh virtual sleeves atomically and idempotently. Each starts with R$250 BTC plus R$500 cash from the same fresh public quote. Restart/repeating POST preserves IDs, balances, start/end and freeze hashes. No old memory is imported: an initial observation may be needed before a later eligible meeting can cite prior own-wallet memory.

The launcher disables real money, Testnet and other paid news clients. It uses the original atomic budget store together with split-v1: **US$10/day UTC total**, including outstanding reservations. This is not US$10 per process or per strategy. Each call's known/uncertain cost remains attributed to its own wallet. Simulated returns are split into realized P&L, open position, initial BTC appreciation and AI cost as in split-v1. No historic holdout is accessed.

## Verification

Run `dotnet test tests/CryptoDash.Application.Tests` and `npm test` / `npm run build` in `frontend`. SignalFinancial tests cover the actual provider parser with synthetic responses, allowed/vetoed pure previews, the real applier with SQLite, source expiry, risk, freeze and duplicate application. Parallel activation tests exercise both protocol versions; shared budget tests contend with the frozen store and two independent sidecar brokers. GitHub Quant verification additionally runs the PostgreSQL acceptance case and existing paper/Testnet harnesses.

Before and after activation compare old runtime DLL hashes and old freeze hashes; expect all unchanged. Check v2 protocol, funding, reconciliation, Frozen state, shared cap and real-money=false through the new report. Preserve old run histories; normal live market processing may append records during the comparison.
