import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import { keys } from './keys';
import type { Health, LogItem, UpdateStatus } from './types';

interface ReleaseNoteGroup {
  title: string;
  items: string[];
}

export interface ReleaseNotesEntry {
  version: string;
  date: string | null;
  groups: ReleaseNoteGroup[];
}

interface VersionNotes {
  currentVersion: string;
  notes: ReleaseNotesEntry | null;
}

export interface Settings {
  updateChecks: boolean;
  updateChecksConfigured: boolean;
  allowInsecureLocalHttp: boolean;
  watcherEnabled: boolean;
  reconciliationInterval: string;
  missingGracePeriod: string;
  configDirectory: string;
  booksDirectory: string;
  webLibrary: boolean;
  webLibraryConfigured: boolean;
  watcherDefault: boolean;
  reconciliationDefault: string;
  incomingInterval: string;
  incomingDefault: string;
}

interface SettingsUpdate {
  updateChecks?: boolean;
  webLibrary?: boolean;
  watcherEnabled?: boolean;
  reconciliationInterval?: string;
  incomingInterval?: string;
}

export function useHealth(): UseQueryResult<Health> {
  return useQuery({
    queryKey: keys.health,
    queryFn: () => api.get<Health>('/api/admin/health'),
    refetchInterval: 30_000,
  });
}

export function useSettings(): UseQueryResult<Settings> {
  return useQuery({
    queryKey: keys.settings,
    queryFn: () => api.get<Settings>('/api/admin/settings'),
  });
}

export function useSaveSettings(): UseMutationResult<Settings, Error, SettingsUpdate> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (request: SettingsUpdate) => api.put<Settings>('/api/admin/settings', request),
    onSettled: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.settings }),
        client.invalidateQueries({ queryKey: keys.update }),
      ]);
    },
  });
}

export function useUpdateStatus(): UseQueryResult<UpdateStatus> {
  return useQuery({
    queryKey: keys.update,
    queryFn: () => api.get<UpdateStatus>('/api/admin/update'),
    staleTime: 15 * 60_000,
  });
}

export function useVersionNotes(): UseQueryResult<VersionNotes> {
  return useQuery({
    queryKey: keys.versionNotes,
    queryFn: () => api.get<VersionNotes>('/api/admin/update/notes'),
    staleTime: Infinity,
  });
}

export function useCheckForUpdate(): UseMutationResult<UpdateStatus, Error, void> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => api.post<UpdateStatus>('/api/admin/update/check'),
    onSuccess: (status) => {
      client.setQueryData(keys.update, status);
    },
  });
}

export function useLogs(level: string): UseQueryResult<LogItem[]> {
  return useQuery({
    queryKey: keys.logs(level),
    queryFn: () =>
      api.get<LogItem[]>(`/api/admin/logs?level=${encodeURIComponent(level)}&limit=1000`),
    refetchInterval: 10_000,
  });
}
