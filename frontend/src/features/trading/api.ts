import { apiClient } from '@/lib/apiClient';
import type { Detail, Parameters, Summary } from './types';

export const tradingApi = {
  list: async () => (await apiClient.get<Summary[]>('/trading/wallets')).data,
  get: async (id: string) => (await apiClient.get<Detail>(`/trading/wallets/${id}`)).data,
  create: async (strategyVersion: string, parameters?: Partial<Parameters>, accountId?: string) =>
    (await apiClient.post<Detail>('/trading/wallets', { strategyVersion, parameters, accountId })).data,
  act: async (id: string, action: string, payload = {}) =>
    (await apiClient.post<Detail>(`/trading/wallets/${id}/${action}`, payload, { timeout: 120_000 })).data,
};
