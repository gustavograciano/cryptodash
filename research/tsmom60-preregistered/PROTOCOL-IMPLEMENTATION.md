# Development implementation contract — 2026-12-09

User selected criterion B before any new holdout access: C1 net return >0; C2 Sharpe >= paired hold; C3 absolute max drawdown smaller than hold; C4 PSR >=0.95 against the fixed per-period Sharpe of paired hold. DSR with all 158 previously registered corrected trials and ddof=0 variance is mandatory diagnostic, not a verdict gate. Record the exception to the original development-pass requirement. No holdout access is authorized by this document or by selecting B.

Candidate: BTCUSDT spot, daily UTC, long/flat at fixed 60-bar momentum >1, target 100%/0%, no short/leverage/stop/trade-risk/daily-loss overlay in this research hypothesis. Trade only at the next opening. A decision needs 61 closed daily bars including t and t-60. First holdout warmup is the 61 closes 2024-11-01 through 2024-12-31 inclusive. Operational risk gates in the paper engine are separate and do not silently alter this research specification.

Ledger: start USDT250 cash; BUY quantity=cash/(open*(1+0.0015)), SELL proceeds=quantity*open*(1-0.0015). Charge each cost on its own notional, including first entry and forced terminal close. Hold uses identical fees and boundaries. No daily rebalancing while target stays long. Positive signal requires valid signal-bar OHLC and volume>0; invalid signal bar selects flat. Continuous calendar is mandatory. No parameter selection, fold reset or optimization.

Daily return t is marked from the wealth before the trade at open(t) to the wealth before the next trade at open(t+1); final interval ends at the final close after liquidation. Future opening is used only for valuation, never for a signal or prior trade. Initial wealth is included in drawdown. State and costs survive checkpoint/segment boundaries.

Development reference uses the previously opened BTC daily data, execution dates 2018-03-05 through 2024-12-31. It is exploratory and already selected, not new independent evidence. Publish alongside the existing risk-sized corrected L60 result and distinguish their policies. Preserve all 158 trial records; do not replace their Sharpes with this new ledger's results.

Metrics: returns in full precision; sample standard deviation ddof=1; pandas sample skew and excess kurtosis+3; Sharpe annualized sqrt(365). PSR uses erfc CDF and the exact user equation with benchmark Sharpe treated as fixed. Degenerate/undefined variance or insufficient moments yields an invalid statistical result, never a pass. PSR at equal SR and SR* must equal 0.5. DSR uses N158 and the frozen full-precision daily Sharpe registry. Neither criterion is changed after development diagnostics.

Tests before any holdout: prefix invariance; same ledger/costs across checkpoints; entry and exit notional fees; next-opening timing; strict ratio boundary; invalid signal bar; initial/terminal dates; same-date paired hold; equal-SR PSR; degenerate samples; explicit one-shot gate denies missing authorization before file I/O. Run these only on synthetic or <=2024 development data.

Holdout remains physically unread. The legacy C# research previously evaluated 2025 for other rules; disclose that historical exposure. It prevents a claim that all of 2025 is untouched project-wide. A separate written opening approval must acknowledge this limitation and the final protocol hash. No future approval is inferred here.
