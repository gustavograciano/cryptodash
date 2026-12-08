import type { TradeSetup, CriterionAssessment } from '../TradingCriteriaPanel';
import type { TechnicalSnapshot } from '../TechnicalPanel';
import type { Parameters } from '../types';
export interface WalletDesk {
  walletId: string; accountId: string; environment: string; strategyVersion: string; symbol: string; interval: string;
  parameterVersion: string; parameters: Parameters; initialCash: number; equity: number; totalPnl: number;
  realizedPnl: number; unrealizedPnl: number; fees: number; freeCash: number; lockedCash: number;
  freeQuantity: number; lockedQuantity: number; remainingExposure: number; accountExposureLimit: number;
  accountExposure: number; accountDailyLossLimit: number; accountMaxOrdersPerDay: number; accountPaused: boolean;
  feedState: string; engineState: string; signal: string; decisionReason: string; riskReason: string; lastDecisionTime: number | null; updatedAt: string;
}
export interface CrewRobot {
  id: string; name: string; role: string; floor: number; color: string;
  kind: 'Anthropic' | 'System' | 'Strategy'; state: string; task: string;
  metricLabel: string; metricValue: string; metricSource: string;
  walletId: string | null; calls: number; costUsd: number;
  desk: WalletDesk | null; seat?: number;
  specialty?: { mandate: string; boundary: string; consults: string[]; sources: string[] } | null;
}
export interface CrewTurn {
  sequence: number; agentId: string; recipientId: string; source: string;
  state: string; text: string; stance: string; createdAt: number;
  inputTokens: number; outputTokens: number; costUsd: number; reasonCode: string;
  evidenceIds?: string[]; consultationId?: string;
  analysis?: Analysis | null;
  paperProposal?: { action: string; evidenceIds: string[]; memoryIds: string[]; riskStance: string } | null;
}
export interface Analysis { hypothesis: string; uncertainty: string; nextLesson: string; direction: string;
  evidence: { evidenceId: string; quote: string; url?: string; publishedAt?: number }[]; memoryIds: string[]; technicalIds?: string[]; assessment?: CriterionAssessment | null; }
export interface CrewRun {
  id: string; walletId: string; correlationId: string | null; state: string;
  activeAgentId: string | null; createdAt: number; completedAt: number | null;
  executionGate: string; turns: CrewTurn[];
  knowledge?: Knowledge | null; technical?: TechnicalSnapshot | null; tradeSetups?: TradeSetup[] | null;
}
export interface Knowledge {
  enabled: boolean; observedAt: number; pollSeconds: number; freshnessSeconds: number;
  sources: { id: string; name: string; url: string; state: string; checkedAt: number | null; succeededAt: number | null; availableItems: number; kind?: string }[];
  items: { id: string; sourceId: string; title: string; url: string; publishedAt: number; fetchedAt: number; expiresAt: number; excerpt?: string; kind?: string; topics?: string[] }[];
}
export interface CrewSnapshot {
  state: string; reason: string; enabled: boolean; credentialsPresent: boolean;
  model: string; dailyBudgetUsd: number; spentUsd: number; reservedUsd: number;
  remainingUsd: number; calls: number; observedAt: number;
  robots: CrewRobot[]; runs: CrewRun[];
  knowledge?: Knowledge | null; technical?: TechnicalSnapshot | null; tradeSetups?: TradeSetup[] | null;
}
export type OfficeFocus = { floor: number | null; agentId: string | null };
