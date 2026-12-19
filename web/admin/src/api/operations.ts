import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api, request } from './client';
import { keys } from './keys';
import type {
  AuditRetentionStatus,
  BackupStatus,
  BackupSummary,
  ImportSummary,
  LogRetentionStatus,
} from './types';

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

export function useAuditRetention(): UseQueryResult<AuditRetentionStatus> {
  return useQuery({
    queryKey: keys.auditRetention,
    queryFn: () => api.get<AuditRetentionStatus>('/api/admin/audit/retention'),
  });
}

export async function countExpiredAuditEvents(days: number): Promise<number> {
  const preview = await api.get<{ count: number }>(
    `/api/admin/audit/retention/expired?days=${String(days)}`,
  );
  return preview.count;
}

export function useSetAuditRetention(): UseMutationResult<
  AuditRetentionStatus,
  Error,
  number | null
> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (maxAgeDays: number | null) =>
      api.put<AuditRetentionStatus>('/api/admin/audit/retention', { maxAgeDays }),
    onSuccess: (status) => {
      client.setQueryData(keys.auditRetention, status);
    },
    onSettled: () => client.invalidateQueries({ queryKey: keys.audit }),
  });
}

export function useLogRetention(): UseQueryResult<LogRetentionStatus> {
  return useQuery({
    queryKey: keys.logRetention,
    queryFn: () => api.get<LogRetentionStatus>('/api/admin/logs/retention'),
  });
}

export function useSetLogRetention(): UseMutationResult<LogRetentionStatus, Error, number | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (capacity: number | null) =>
      api.put<LogRetentionStatus>('/api/admin/logs/retention', { capacity }),
    onSuccess: (status) => {
      client.setQueryData(keys.logRetention, status);
    },
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: keys.logRetention });
      await client.invalidateQueries({ queryKey: ['logs'] });
      await client.invalidateQueries({ queryKey: keys.audit });
    },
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
