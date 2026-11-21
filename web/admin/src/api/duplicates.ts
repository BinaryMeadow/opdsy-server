import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import type { Paged } from './types';

export type DuplicateKind = 'exact' | 'likely';

export interface DuplicateFile {
  id: number;
  libraryId: number;
  libraryName: string;
  relativePath: string;
  mediaType: string;
  length: number;
  contentHash: string | null;
  publicationId: number | null;
  publicationTitle: string | null;
  canDelete: boolean;
}

export interface DuplicateGroup {
  kind: 'Exact' | 'Likely';
  key: string;
  title: string | null;
  author: string | null;
  totalBytes: number;
  files: DuplicateFile[];
}

export function useDuplicates(
  kind: DuplicateKind,
  skip: number,
  take = 25,
): UseQueryResult<Paged<DuplicateGroup>> {
  return useQuery({
    queryKey: ['duplicates', kind, skip, take],
    queryFn: () =>
      api.get<Paged<DuplicateGroup>>(
        `/api/admin/duplicates?${new URLSearchParams({ kind, skip: String(skip), take: String(take) }).toString()}`,
      ),
    placeholderData: keepPreviousData,
  });
}

export function useDeleteDuplicate(): UseMutationResult<unknown, Error, number> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (fileId: number) => api.delete(`/api/admin/duplicates/files/${String(fileId)}`),
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: ['duplicates'] });
    },
  });
}
