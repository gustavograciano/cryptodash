export interface CrewRobot {
  id: string; name: string; role: string; floor: number; color: string;
  kind: 'Anthropic' | 'System'; state: string; task: string;
  metricLabel: string; metricValue: string; metricSource: string;
  walletId: string | null; calls: number; costUsd: number;
}
export interface CrewTurn {
  sequence: number; agentId: string; recipientId: string; source: string;
  state: string; text: string; stance: string; createdAt: number;
  inputTokens: number; outputTokens: number; costUsd: number; reasonCode: string;
}
export interface CrewRun {
  id: string; walletId: string; correlationId: string | null; state: string;
  activeAgentId: string | null; createdAt: number; completedAt: number | null;
  executionGate: string; turns: CrewTurn[];
}
export interface CrewSnapshot {
  state: string; reason: string; enabled: boolean; credentialsPresent: boolean;
  model: string; dailyBudgetUsd: number; spentUsd: number; reservedUsd: number;
  remainingUsd: number; calls: number; observedAt: number;
  robots: CrewRobot[]; runs: CrewRun[];
}
export type OfficeFocus = { floor: number | null; agentId: string | null };
