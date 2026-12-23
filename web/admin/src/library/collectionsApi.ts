import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import type { WebCollectionMembership, WebCollectionSummary } from './types';
import { api } from '../api/client';

/** Matches the server's CollectionLimits. */
export const COLLECTION_LIMITS = { name: 60, description: 280, idsPerRequest: 500 } as const;

const ROOT = '/api/library/collections';

interface CollectionFields {
  name: string;
  description: string | null;
  showOnHome: boolean;
}

interface CollectionChange {
  collection: WebCollectionSummary;
  changed: number;
}

export type CollectionAction =
  | { kind: 'create'; fields: CollectionFields; publicationIds?: number[] }
  | { kind: 'update'; id: number; fields: Partial<CollectionFields> }
  | { kind: 'delete'; id: number }
  | { kind: 'add'; id: number; publicationIds: number[] }
  | { kind: 'remove'; id: number; publicationIds: number[] }
  | { kind: 'reorder'; id: number; publicationIds: number[] }
  | { kind: 'home'; ids: number[] };

function collectionPath(id: number, suffix = ''): string {
  return `${ROOT}/${String(id)}${suffix}`;
}

function membershipsKey(publicationId: number): readonly unknown[] {
  return ['library', 'memberships', publicationId];
}

export function useCollectionMemberships(
  publicationId: number,
  enabled = true,
): UseQueryResult<WebCollectionMembership[]> {
  return useQuery({
    queryKey: membershipsKey(publicationId),
    queryFn: () =>
      api.get<WebCollectionMembership[]>(
        `/api/library/publications/${String(publicationId)}/collections`,
      ),
    enabled,
  });
}

async function inBatches(
  kind: 'add' | 'remove',
  id: number,
  publicationIds: readonly number[],
): Promise<CollectionChange | undefined> {
  let last: CollectionChange | undefined;
  for (let index = 0; index < publicationIds.length; index += COLLECTION_LIMITS.idsPerRequest) {
    last = await api.post<CollectionChange>(
      collectionPath(id, kind === 'add' ? '/items' : '/items/remove'),
      { publicationIds: publicationIds.slice(index, index + COLLECTION_LIMITS.idsPerRequest) },
    );
  }
  return last;
}

function runCollectionAction(action: CollectionAction): Promise<unknown> {
  switch (action.kind) {
    case 'create':
      return api.post<WebCollectionSummary>(ROOT, {
        ...action.fields,
        publicationIds: action.publicationIds ?? [],
      });
    case 'update':
      return api.patch<WebCollectionSummary>(collectionPath(action.id), action.fields);
    case 'delete':
      return api.delete(collectionPath(action.id));
    case 'add':
    case 'remove':
      return inBatches(action.kind, action.id, action.publicationIds);
    case 'reorder':
      return api.put<CollectionChange>(collectionPath(action.id, '/items/order'), {
        publicationIds: action.publicationIds,
      });
    case 'home':
      return api.put<WebCollectionSummary[]>(`${ROOT}/home`, { ids: action.ids });
  }
}

export function useCollectionAction(): UseMutationResult<unknown, Error, CollectionAction> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: runCollectionAction,
    onSuccess: (_, action) => {
      if (action.kind === 'delete') {
        client.removeQueries({ queryKey: ['library', 'collections', action.id] });
      }
    },
    onSettled: () => client.invalidateQueries({ queryKey: ['library'] }),
  });
}
