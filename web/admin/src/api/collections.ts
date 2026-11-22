import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import type { Paged } from './types';

export interface CollectionSummary {
  id: number;
  name: string;
  description: string | null;
  itemCount: number;
  coverPublicationId: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface CollectionItem {
  publicationId: number;
  position: number;
  title: string;
  authors: string | null;
  unavailable: boolean;
}

export interface CollectionDetail {
  id: number;
  name: string;
  description: string | null;
  createdAt: string;
  updatedAt: string;
  items: CollectionItem[];
}

export interface CollectionRequest {
  name: string;
  description: string | null;
}

const BASE = '/api/admin/collections';
const collectionsKey = ['collections'] as const;

export function useAdminCollections(
  query: string,
  skip: number,
  take = 50,
): UseQueryResult<Paged<CollectionSummary>> {
  return useQuery({
    queryKey: [...collectionsKey, 'list', query, skip, take],
    queryFn: () =>
      api.get<Paged<CollectionSummary>>(
        `${BASE}?${new URLSearchParams({ q: query, skip: String(skip), take: String(take) }).toString()}`,
      ),
    placeholderData: keepPreviousData,
  });
}

export function useAdminCollection(id: number): UseQueryResult<CollectionDetail> {
  return useQuery({
    queryKey: [...collectionsKey, 'detail', id],
    queryFn: () => api.get<CollectionDetail>(`${BASE}/${String(id)}`),
  });
}

export function usePublicationCollections(
  publicationId: number,
): UseQueryResult<CollectionSummary[]> {
  return useQuery({
    queryKey: [...collectionsKey, 'publication', publicationId],
    queryFn: () =>
      api.get<CollectionSummary[]>(`/api/admin/publications/${String(publicationId)}/collections`),
  });
}

function useInvalidate(): () => Promise<void> {
  const client = useQueryClient();
  return async () => {
    await Promise.all([
      client.invalidateQueries({ queryKey: collectionsKey }),
      client.invalidateQueries({ queryKey: ['library'] }),
    ]);
  };
}

export type CollectionAction =
  | { kind: 'create'; request: CollectionRequest }
  | { kind: 'update'; id: number; request: CollectionRequest }
  | { kind: 'delete'; id: number }
  | { kind: 'add'; id: number; publicationIds: number[] }
  | { kind: 'reorder'; id: number; publicationIds: number[] }
  | { kind: 'remove'; id: number; publicationId: number };

function run(action: CollectionAction): Promise<unknown> {
  switch (action.kind) {
    case 'create':
      return api.post<CollectionSummary>(BASE, action.request);
    case 'update':
      return api.put(`${BASE}/${String(action.id)}`, action.request);
    case 'delete':
      return api.delete(`${BASE}/${String(action.id)}`);
    case 'add':
      return api.post(`${BASE}/${String(action.id)}/items`, {
        publicationIds: action.publicationIds,
      });
    case 'reorder':
      return api.put(`${BASE}/${String(action.id)}/items`, {
        publicationIds: action.publicationIds,
      });
    case 'remove':
      return api.delete(`${BASE}/${String(action.id)}/items/${String(action.publicationId)}`);
  }
}

async function runInBatches(
  kind: 'add' | 'remove',
  id: number,
  publicationIds: readonly number[],
): Promise<void> {
  if (kind === 'add') {
    for (let index = 0; index < publicationIds.length; index += 500) {
      await run({ kind, id, publicationIds: publicationIds.slice(index, index + 500) });
    }
    return;
  }
  for (const publicationId of publicationIds) {
    await run({ kind, id, publicationId });
  }
}

export function useCollectionAction(): UseMutationResult<unknown, Error, CollectionAction> {
  const client = useQueryClient();
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: run,
    onSuccess: (_, action) => {
      if (action.kind === 'delete') {
        client.removeQueries({ queryKey: [...collectionsKey, 'detail', action.id] });
      }
    },
    onSettled: invalidate,
  });
}

export function useBulkCollection(): UseMutationResult<
  void,
  Error,
  { kind: 'add' | 'remove'; id: number; publicationIds: number[] }
> {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: ({ kind, id, publicationIds }) => runInBatches(kind, id, publicationIds),
    onSettled: invalidate,
  });
}

export interface CollectionMatchRequest {
  query: string;
  libraryId: number | null;
  author: string;
  series: string;
}

export interface CollectionMatchResult {
  matched: number;
  added: number;
  collection: CollectionDetail;
}

export function useAddMatching(): UseMutationResult<
  CollectionMatchResult,
  Error,
  { id: number; request: CollectionMatchRequest }
> {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: ({ id, request }) =>
      api.post<CollectionMatchResult>(`${BASE}/${String(id)}/items/matching`, request),
    onSettled: invalidate,
  });
}
