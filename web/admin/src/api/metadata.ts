import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import type { BookRating } from './override';
import type { Paged } from './types';

export interface MetadataProviderSettings {
  id: string;
  name: string;
  enabled: boolean;
  ready: boolean;
  requiresApiKey: boolean;
  acceptsApiKey: boolean;
  apiKeySet: boolean;
  apiKeyHint: string | null;
  apiKeySource: 'configuration' | 'settings' | null;
  mediaKinds: string[];
  attribution: string;
  termsUrl: string;
}

export interface ProviderTestResult {
  provider: string;
  ok: boolean;
  status: string;
  message: string | null;
  elapsedMs: number;
}

export interface MetadataSettings {
  enabled: boolean;
  allowedByConfiguration: boolean;
  checkNewEnabled: boolean;
  fastScanEnabled: boolean;
  autoFillEnabled: boolean;
  autoFillThreshold: number;
  providers: MetadataProviderSettings[];
  priority: string[];
  priorityCustomised: boolean;
}

type ReadOnlySettings = 'allowedByConfiguration' | 'providers' | 'priorityCustomised';
export type MetadataSettingsUpdate = Partial<Omit<MetadataSettings, ReadOnlySettings>> & {
  providers?: Record<string, { enabled?: boolean; apiKey?: string }>;
};

export interface MetadataValues {
  title: string | null;
  subtitle: string | null;
  authors: string[];
  description: string | null;
  publisher: string | null;
  published: string | null;
  language: string | null;
  series: string | null;
  seriesPosition: number | null;
  tags: string[];
  coverUrl: string | null;
  rating?: BookRating | null;
}

export type SuggestionTarget = 'server' | 'file';

export interface MetadataSuggestion {
  id: number;
  publicationId: number;
  title: string;
  authors: string[];
  hasCover: boolean;
  provider: string;
  providerName: string;
  candidateId: string;
  score: number;
  sourceUrl: string | null;
  fields: string[];
  current: MetadataValues;
  proposed: MetadataValues;
  canWriteFile: boolean;
  status: string;
  createdAt: string;
}

export interface SuggestionScan {
  status: 'idle' | 'running' | 'completed' | 'cancelled';
  libraryId: number | null;
  total: number;
  processed: number;
  found: number;
  failed: number;
  rated: number;
  matched: number;
  startedAt: string | null;
  completedAt: string | null;
}

export interface SuggestionFilter {
  libraryId: number | null;
  minScore: number;
}

export interface BulkApplyResult {
  applied: number;
  skipped: number;
  failed: number;
  remaining: number;
}

const SETTINGS_KEY = ['metadata', 'settings'];
const SCAN_KEY = ['metadata', 'suggestions', 'scan'];
const LIST_KEY = ['metadata', 'suggestions', 'list'];

export function useMetadataSettings(): UseQueryResult<MetadataSettings> {
  return useQuery({
    queryKey: SETTINGS_KEY,
    queryFn: () => api.get<MetadataSettings>('/api/admin/metadata/settings'),
  });
}

export function useTestProvider(): UseMutationResult<ProviderTestResult, Error, string> {
  return useMutation({
    mutationFn: (provider: string) =>
      api.post<ProviderTestResult>(
        `/api/admin/metadata/providers/${encodeURIComponent(provider)}/test`,
      ),
  });
}

export function useUpdateMetadataSettings(): UseMutationResult<
  MetadataSettings,
  Error,
  MetadataSettingsUpdate
> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (update: MetadataSettingsUpdate) =>
      api.put<MetadataSettings>('/api/admin/metadata/settings', update),
    onSuccess: (settings) => {
      client.setQueryData(SETTINGS_KEY, settings);
    },
  });
}

export function useSuggestionScan(): UseQueryResult<SuggestionScan> {
  const client = useQueryClient();
  return useQuery({
    queryKey: SCAN_KEY,
    queryFn: async () => {
      const scan = await api.get<SuggestionScan>('/api/admin/metadata/suggestions/scan');
      if (scan.status === 'running') {
        await client.invalidateQueries({ queryKey: LIST_KEY });
      }
      return scan;
    },
    refetchInterval: (query) => (query.state.data?.status === 'running' ? 1500 : false),
  });
}

export function useStartSuggestionScan(): UseMutationResult<SuggestionScan, Error, number | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (libraryId: number | null) =>
      api.post<SuggestionScan>('/api/admin/metadata/suggestions/scan', { libraryId }),
    onSuccess: (scan) => {
      client.setQueryData(SCAN_KEY, scan);
    },
  });
}

export function useCancelSuggestionScan(): UseMutationResult<unknown, Error, void> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => api.post('/api/admin/metadata/suggestions/scan/cancel'),
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: SCAN_KEY });
    },
  });
}

export function useSuggestions(
  filter: SuggestionFilter,
  skip: number,
  take: number,
): UseQueryResult<Paged<MetadataSuggestion>> {
  const params = new URLSearchParams({
    minScore: String(filter.minScore),
    skip: String(skip),
    take: String(take),
  });
  if (filter.libraryId !== null) {
    params.set('libraryId', String(filter.libraryId));
  }
  return useQuery({
    queryKey: [...LIST_KEY, filter.libraryId, filter.minScore, skip, take],
    queryFn: () =>
      api.get<Paged<MetadataSuggestion>>(`/api/admin/metadata/suggestions?${params.toString()}`),
    placeholderData: keepPreviousData,
  });
}

function useSuggestionMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
): UseMutationResult<TResult, Error, TVariables> {
  const client = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: LIST_KEY });
      await client.invalidateQueries({ queryKey: ['publications'] });
    },
  });
}

export interface SuggestionEdits {
  title?: string;
  subtitle?: string;
  authors?: string[];
  description?: string;
  publisher?: string;
  published?: string;
  language?: string;
  series?: string;
  seriesPosition?: number;
  tags?: string[];
}

export interface ApplySuggestion {
  id: number;
  target: SuggestionTarget;
  fields?: string[];
  values?: SuggestionEdits;
}

export function useApplySuggestion(): UseMutationResult<unknown, Error, ApplySuggestion> {
  return useSuggestionMutation(({ id, target, fields, values }: ApplySuggestion) =>
    api.post(`/api/admin/metadata/suggestions/${String(id)}/apply`, { target, fields, values }),
  );
}

export function useDismissSuggestion(): UseMutationResult<unknown, Error, number> {
  return useSuggestionMutation((id: number) =>
    api.post(`/api/admin/metadata/suggestions/${String(id)}/dismiss`),
  );
}

export function useApplyAllSuggestions(): UseMutationResult<
  BulkApplyResult,
  Error,
  SuggestionFilter & { target: SuggestionTarget }
> {
  return useSuggestionMutation((request: SuggestionFilter & { target: SuggestionTarget }) =>
    api.post<BulkApplyResult>('/api/admin/metadata/suggestions/apply', request),
  );
}

export interface MatchField {
  field: string;
  locked: boolean;
  changed: boolean;
  candidateEmpty: boolean;
}

export interface MatchCandidate {
  provider: string;
  providerName: string;
  candidateId: string;
  score: number;
  sourceUrl: string | null;
  values: MetadataValues;
  fields: MatchField[];
}

export interface MatchSearch {
  publicationId: number;
  candidates: MatchCandidate[];
}

export interface MatchApply {
  provider: string;
  candidateId: string;
  fields: string[];
  includeCover: boolean;
}

export function matchChanges(candidate: MatchCandidate): MatchApply {
  const usable = candidate.fields.filter((f) => f.changed && !f.locked && !f.candidateEmpty);
  return {
    provider: candidate.provider,
    candidateId: candidate.candidateId,
    fields: usable.filter((f) => f.field !== 'cover').map((f) => f.field),
    includeCover: usable.some((f) => f.field === 'cover'),
  };
}

export function useMatchSearch(
  publicationId: number,
): UseMutationResult<MatchSearch, Error, string> {
  return useMutation({
    mutationFn: (query: string) =>
      api.post<MatchSearch>(
        `/api/admin/publications/${String(publicationId)}/metadata/search`,
        query.trim() === '' ? { limit: 12 } : { query: query.trim(), limit: 12 },
      ),
  });
}

export function useApplyMatch(
  publicationId: number,
): UseMutationResult<unknown, Error, MatchApply> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (apply: MatchApply) =>
      api.post(`/api/admin/publications/${String(publicationId)}/metadata/apply`, apply),
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: ['library'] });
      await client.invalidateQueries({ queryKey: ['metadata', 'suggestions'] });
    },
  });
}

export function candidateCover(publicationId: number, candidate: MatchCandidate): string | null {
  if (candidate.values.coverUrl === null) {
    return null;
  }
  const query = new URLSearchParams({
    provider: candidate.provider,
    candidate: candidate.candidateId,
  });
  return `/api/admin/publications/${String(publicationId)}/metadata/cover?${query.toString()}`;
}
