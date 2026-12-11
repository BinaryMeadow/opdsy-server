import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api, request } from './client';
import { keys } from './keys';
import type { BackupStatus, BackupSummary, ImportSummary } from './types';

export const exportPath = '/api/admin/export';

export function backupPath(name: string): string {
  return `/api/admin/backups/${encodeURIComponent(name)}`;
}

export function progressPath(userId: number): string {
  return `/api/admin/users/${String(userId)}/progress`;
}

export function useBackups(): UseQueryResult<BackupStatus> {
  return useQuery({
    queryKey: keys.backups,
    queryFn: () => api.get<BackupStatus>('/api/admin/backups'),
  });
}

export function useCreateBackup(): UseMutationResult<BackupSummary, Error, void> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => api.post<BackupSummary>('/api/admin/backups'),
    onSettled: () => client.invalidateQueries({ queryKey: keys.backups }),
  });
}

export function useDeleteBackup(): UseMutationResult<unknown, Error, string> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (name: string) => api.delete(backupPath(name)),
    onSettled: () => client.invalidateQueries({ queryKey: keys.backups }),
  });
}

export function useBackupRetention(): UseMutationResult<BackupStatus, Error, number | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (maxAgeDays: number | null) =>
      api.put<BackupStatus>('/api/admin/backups/retention', { maxAgeDays }),
    onSuccess: (status) => {
      client.setQueryData(keys.backups, status);
    },
    onSettled: () => client.invalidateQueries({ queryKey: keys.backups }),
  });
}

export function useImport(): UseMutationResult<ImportSummary, Error, File> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (file: File) =>
      request<ImportSummary>('POST', '/api/admin/import', {
        raw: new Blob([file], { type: 'application/zip' }),
      }),
    onSuccess: () => client.invalidateQueries(),
  });
}
