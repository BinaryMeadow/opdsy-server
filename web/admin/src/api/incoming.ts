import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import { keys } from './keys';

export interface IncomingWaitingFile {
  path: string;
  reason: string;
}

export interface IncomingStatus {
  path: string;
  exists: boolean;
  checkedAt: string | null;
  filedAt: string | null;
  filed: number;
  settling: number;
  waiting: IncomingWaitingFile[];
}

const incomingKey = (libraryId: number) => ['libraries', libraryId, 'incoming'] as const;

export function useIncomingStatus(libraryId: number): UseQueryResult<IncomingStatus> {
  return useQuery({
    queryKey: incomingKey(libraryId),
    queryFn: () => api.get<IncomingStatus>(`/api/admin/libraries/${String(libraryId)}/incoming`),
    refetchInterval: 10_000,
  });
}

export function useCheckIncoming(
  libraryId: number,
): UseMutationResult<IncomingStatus, Error, void> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () =>
      api.post<IncomingStatus>(`/api/admin/libraries/${String(libraryId)}/incoming/check`),
    onSuccess: (status) => {
      client.setQueryData(incomingKey(libraryId), status);
      void client.invalidateQueries({ queryKey: keys.libraries });
    },
  });
}
