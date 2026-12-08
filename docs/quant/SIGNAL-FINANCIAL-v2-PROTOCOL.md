# Signal/financial separation — prospective paper v2

Registered 2026-12-08, before implementing or running the v2 tests. This is an engineering reliability experiment, not evidence of a profitable strategy.

## Immutable comparison

The original paper process (5080) and split-v1 process (5081), their binaries, configurations, balances, ledgers, memories, freeze hashes and end dates stay in place. No replayed historical decision is sent to either process. No historical holdout is read.

Create a distinct split-v2 SQLite database/process on 5082. Start prospectively from one fresh public BTCBRL quote: two independent R$750 virtual sleeves, each R$250 BTC plus R$500 cash. These are separate comparison capital, not transfers or added capital in the existing tests. End at the original frozen experiment's end date. No inherited trades or memories. Repeating activation or restarting must not reset balances or extend dates.

## Hypothesis and fixed behavior

Separating a deterministic technical signal, a news/memory interpretation, and a deterministic financial veto removes duplicated model-generated action fields without weakening any source, freshness, risk or execution check.

- Keep Nova's 15m SMA5/20 cross and Lyra's 15m SMA20 ±1% envelope unchanged.
- Keep relevant fresh BTC news, exact verifiable citations and prior own-wallet/own-agent memories mandatory; Pending is context, never validated success. Keep reviewed adverse memory and news conflict as valid reasons to wait.
- On criterion-bearing v2 calls the model returns its narrative, cited references, news effect and memory effect. It does not return action, direction, reason code or a paper proposal. Reject responses that inject these fields; never silently rewrite an invalid legacy response into an order.
- Backend derives the criterion outcome once using the existing mapping and builds the matching assessment/proposal/reference set. Aegis review and all existing application-time checks remain mandatory. No automatic paid repair/retry.
- Record and show the raw technical candidate, evidence-based strategy action, requested action, financial permission/veto code, and order outcome separately. A financial refusal must not erase the technical candidate or claim the strategy found no trigger.
- Financial eligibility is computed by the trading engine, never inferred from model prose. A read-only preview must use the same sizing and checks as actual order authorization, reserve nothing, and create no decision/order. Recheck against fresh state when applying the meeting and keep next-event paper execution.
- Keep existing sizing: R$75 entry cap per sleeve, 50% exposure, 1% planned trade risk, 3% daily risk/loss, 10% drawdown, quantity/tick/minimum filters, six combined discretionary intents/day in this new split. Existing stops/targets remain active.
- Use the existing atomic global budget store for original, split-v1 and split-v2 together. Cap US$10 per UTC day including outstanding/unknown reservations; costs remain attributed to the originating wallet. No new allowance, no unconfirmed refund, no paid diagnostic calls.
- Real money, live execution and Binance Testnet remain disabled. The v2 launcher must reject sharing a trading database with existing runtimes and fail if the global budget store is absent.

## Preregistered acceptance checks

1. Valid bullish/bearish criterion input produces one internally consistent backend assessment/proposal; neutral news and Pending memory do not fabricate a veto. Real conflicting news/adverse reviewed memory still produce HOLD.
2. Attempts to supply BUY/HOLD contradictions, HOLD/CriteriaMet, fabricated news IDs, technical IDs as news, foreign memories, unsupported effects or legacy fields to v2 are rejected. Existing v1 behavior remains unchanged.
3. Sufficient cash with exposure room below minimum is explicitly an exposure/minimum veto, not a cash veto. Test cash shortage, quantity rounding, SELL minimum, operational refusal and allowed BUY/SELL. Preview and actual authorization agree and preview leaves state unchanged.
4. Meeting/application tests preserve Aegis, source freshness, same closed candle, freeze, reconciliation, duplicate-run and order-slot controls. A veto makes no order or reservation while the candidate remains visible.
5. Isolation, idempotent activation/restart and shared-budget competition across multiple sidecars pass. Spent plus reserved never obtains a separate US$10 allowance.
6. Appropriate backend/frontend checks and GitHub CI pass before activation. Hash-check both existing runtimes and all three old freeze records before/after. Verify new rules Frozen, real money false, shared cap 10, exact initial funding and reconciliation.

## Interpretation

Report reliability, typed refusals, actual fills, realized P&L, open BTC mark and allocated AI expense separately. Do not infer missed profit from historical snapshots or claim profitability from this engineering change. Any subsequent change receives another version; do not modify the old experiments to improve comparison results.
