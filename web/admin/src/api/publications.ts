import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api, request } from './client';
import { keys } from './keys';
import type { MetadataOverride } from './override';
import type {
  FileListItem,
  FileState,
  MetadataEdit,
  Paged,
  PublicationDetail,
  PublicationListItem,
  PublicationSort,
  PublicationStatusFilter,
} from './types';

export const PUBLICATIONS_PAGE_SIZE = 25;
const PAGE_SIZE = PUBLICATIONS_PAGE_SIZE;

function search(values: Record<string, string | number | null>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== '') {
      params.set(key, String(value));
    }
  }
  return params.toString();
}

export interface PublicationListFilters {
  status?: PublicationStatusFilter;
  sort?: PublicationSort;
  author?: string;
  series?: string;
}

export function usePublications(
  query: string,
  libraryId: number | null,
  skip: number,
  { status = '', sort = '', author = '', series = '' }: PublicationListFilters = {},
): UseQueryResult<Paged<PublicationListItem>> {
  return useQuery({
    queryKey: keys.publications(query, libraryId, skip, { status, sort, author, series }),
    queryFn: () =>
      api.get<Paged<PublicationListItem>>(
        `/api/admin/publications?${search({ q: query, libraryId, status, sort, author, series, skip, take: PAGE_SIZE })}`,
      ),
    placeholderData: keepPreviousData,
  });
}

export function useFiles(state: FileState, skip: number): UseQueryResult<Paged<FileListItem>> {
  return useQuery({
    queryKey: keys.files(state, skip),
    queryFn: () =>
      api.get<Paged<FileListItem>>(`/api/admin/files?${search({ state, skip, take: PAGE_SIZE })}`),
    placeholderData: keepPreviousData,
    refetchInterval: 10_000,
  });
}

export function usePublication(id: number): UseQueryResult<PublicationDetail> {
  return useQuery({
    queryKey: keys.publication(id),
    queryFn: () => api.get<PublicationDetail>(`/api/admin/publications/${String(id)}`),
  });
}

export function useHistory(id: number): UseQueryResult<MetadataEdit[]> {
  return useQuery({
    queryKey: keys.history(id),
    queryFn: () =>
      api.get<MetadataEdit[]>(`/api/admin/publications/${String(id)}/metadata/history`),
  });
}

export type MetadataAction =
  | { kind: 'save'; override: MetadataOverride }
  | { kind: 'clear' }
  | { kind: 'rollback'; editId: number };

export function useMetadataAction(id: number): UseMutationResult<unknown, Error, MetadataAction> {
  const client = useQueryClient();
  const base = `/api/admin/publications/${String(id)}/metadata`;
  return useMutation({
    mutationFn: (action: MetadataAction) => {
      switch (action.kind) {
        case 'save':
          return api.put(base, action.override);
        case 'clear':
          return api.delete(base);
        case 'rollback':
          return api.post(`${base}/history/${String(action.editId)}/rollback`);
      }
    },
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.publication(id) }),
        client.invalidateQueries({ queryKey: ['publications'] }),
      ]);
    },
  });
}

export function useCoverAction(id: number): UseMutationResult<unknown, Error, File | null> {
  const client = useQueryClient();
  const path = `/api/admin/publications/${String(id)}/cover`;
  return useMutation({
    mutationFn: (file: File | null) =>
      file === null ? api.delete(path) : request('PUT', path, { raw: file }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.publication(id) }),
  });
}

export function useClearMissing(): UseMutationResult<unknown, Error, number | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (fileId: number | null) =>
      api.delete(
        fileId === null ? '/api/admin/files/missing' : `/api/admin/files/${String(fileId)}`,
      ),
    onSettled: () =>
      Promise.all([
        client.invalidateQueries({ queryKey: ['files'] }),
        client.invalidateQueries({ queryKey: ['publications'] }),
        client.invalidateQueries({ queryKey: ['duplicates'] }),
      ]),
  });
}

export function useDeletePublication(): UseMutationResult<unknown, Error, number> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api.delete(`/api/admin/publications/${String(id)}`),
    onSuccess: (_, id) => {
      client.removeQueries({ queryKey: keys.publication(id) });
    },
    onSettled: () =>
      Promise.all([
        client.invalidateQueries({ queryKey: ['publications'] }),
        client.invalidateQueries({ queryKey: ['files'] }),
        client.invalidateQueries({ queryKey: ['duplicates'] }),
      ]),
  });
}
