import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import { keys } from './keys';
import { useDeleteById } from './mutations';
import type { LibraryRequest, LibrarySummary, ScanStatus } from './types';

export function useLibraries(poll = false): UseQueryResult<LibrarySummary[]> {
  return useQuery({
    queryKey: keys.libraries,
    queryFn: () => api.get<LibrarySummary[]>('/api/admin/libraries'),
    refetchInterval: (query) =>
      poll || query.state.data?.some((library) => library.scanning || library.queued) === true
        ? 2000
        : false,
  });
}

function latestCompleted(status: ScanStatus | undefined): number | undefined {
  return status?.history.find((item) => item.completedAt !== null)?.id;
}

export function useScans(): UseQueryResult<ScanStatus> {
  const client = useQueryClient();
  return useQuery({
    queryKey: keys.scans,
    queryFn: async () => {
      const previous = client.getQueryData<ScanStatus>(keys.scans);
      const next = await api.get<ScanStatus>('/api/admin/scans');
      if (previous !== undefined && latestCompleted(previous) !== latestCompleted(next)) {
        void client.invalidateQueries({ queryKey: ['files'] });
        void client.invalidateQueries({ queryKey: keys.libraries });
      }
      return next;
    },
    refetchInterval: (query) =>
      query.state.data !== undefined &&
      (query.state.data.running !== null || query.state.data.queued.length > 0)
        ? 2000
        : 10_000,
  });
}

interface SaveLibrary {
  id: number | null;
  request: LibraryRequest;
}

export function useSaveLibrary(): UseMutationResult<{ id: number }, Error, SaveLibrary> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: SaveLibrary) =>
      id === null
        ? api.post<{ id: number }>('/api/admin/libraries', request)
        : api.put<{ id: number }>(`/api/admin/libraries/${String(id)}`, request),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.libraries }),
  });
}

export function useReorderLibraries(): UseMutationResult<unknown, Error, LibrarySummary[]> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (ordered: LibrarySummary[]) =>
      api.put('/api/admin/libraries/order', { ids: ordered.map((library) => library.id) }),
    onMutate: async (ordered) => {
      await client.cancelQueries({ queryKey: keys.libraries });
      client.setQueryData(keys.libraries, ordered);
    },
    onSettled: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.libraries }),
        client.invalidateQueries({ queryKey: ['library'] }),
      ]);
    },
  });
}

export function useDeleteLibrary(): UseMutationResult<unknown, Error, number> {
  return useDeleteById('/api/admin/libraries', keys.libraries);
}

export function useStartScan(): UseMutationResult<unknown, Error, number | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: number | null) =>
      id === null
        ? api.post('/api/admin/scans')
        : api.post(`/api/admin/libraries/${String(id)}/scan`),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.libraries }),
        client.invalidateQueries({ queryKey: keys.scans }),
      ]);
    },
  });
}

export function toRequest(library: LibrarySummary): LibraryRequest {
  return {
    name: library.name,
    path: library.path,
    include: library.include,
    exclude: library.exclude,
    kind: library.kind,
    mode: library.mode,
    template: library.template,
    fallbackTemplates: library.fallbackTemplates,
    rules: library.rules,
    incoming: library.incoming,
    skipSubfolderMatching: library.skipSubfolderMatching,
    excludeFromAuthors: library.excludeFromAuthors,
  };
}

export function splitList(value: string): string[] {
  return value
    .split(/[\n,]/)
    .map((item) => item.trim())
    .filter((item) => item.length > 0);
}
