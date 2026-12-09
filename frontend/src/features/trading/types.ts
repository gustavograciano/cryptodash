export interface Parameters {
  initialCash: number; fastPeriod: number; slowPeriod: number; feeRate: number; slippageRate: number;
  stopFraction: number; targetFraction: number; maxTradeLossFraction: number; maxDailyLossFraction: number;
  maxDrawdownFraction: number; maxExposureFraction: number; maxOrdersPerDay: number;
  quantityStep: number; priceTick: number; minNotional: number; meanReversionBand: number;
}
export interface Summary {
  accountId: string; walletId: string; environment: string; strategyVersion: string; symbol: string; interval: string;
  initialCash: number; equity: number; realizedPnl: number; fees: number; paused: boolean;
  feedState: string; lastOpenTime: number | null; updatedAt: string;
}
export interface Candle { openTime: number; closeTime: number; open: number; high: number; low: number; close: number; volume: number }
export interface Fill { id: string; time: number; price: number; quantity: number; commission: number; commissionAsset: string; cashDelta: number; assetDelta: number; realizedPnl: number; observationId?: string; referencePrice?: number }
export interface Order { id: string; side: string; kind: string; status: string; reason: string; quantity: number; reservedCash: number; stopPrice: number; targetPrice: number; eligibleOpenTime: number; fills: Fill[] }
export interface Decision {
  correlationId: string; openTime: number; closeTime: number; signal: string; reason: string; fast: number | null; slow: number | null;
  riskAllowed: boolean; riskReason: string; plannedLoss: number; equity: number; benchmark: number;
  drawdownPct: number; cash: number; quantity: number; orders: Order[]; observationId?: string;
}
export interface Detail {
  summary: Summary; feedReason: string; parameters: Parameters; parameterVersion: string; freeCash: number; lockedCash: number;
  freeQuantity: number; lockedQuantity: number; unrealizedPnl: number; remainingExposure: number; reconciled: boolean;
  reconciliationReason: string; protectionState: string; aiCost: number;
  dataset: { id: string; exchange: string; symbol: string; interval: string; baseAsset: string; quoteAsset: string; volumeUnit: string; source: string; sourceChecksum: string; count: number; candles: Candle[] };
  decisions: Decision[];
  paper?: { state: string; reason: string; activatedAt: string; lastReceivedAt?: string; lastEventTime?: number;
    lastRecoveryAt?: string; lastPrice: number; eventAgeSeconds?: number; reconnections: number; duplicateEvents: number; rejectedEvents: number; workerEnabled: boolean;
    clockOffsetMilliseconds?: number; clockSynchronized: boolean };
}
export interface Observation { id: string; eventTime: number; openTime: number; receivedAt: string; price: number; rawPayload: string }
