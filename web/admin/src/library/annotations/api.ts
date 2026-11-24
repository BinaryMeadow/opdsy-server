import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from '../../api/client';
import { publicationPath } from '../api';
import type { WebAnnotation } from './model';
import { itemsOf, toDocument } from './model';

function key(publicationId: number): unknown[] {
  return ['library', 'annotations', publicationId];
}

function annotationPath(id: string): string {
  return `/api/library/annotations/${id}`;
}

export function useAnnotations(publicationId: number): UseQueryResult<WebAnnotation[]> {
  return useQuery({
    queryKey: key(publicationId),
    queryFn: async () => itemsOf(await api.get(publicationPath(publicationId, '/annotations'))),
    staleTime: 0,
  });
}

function replace(list: WebAnnotation[] | undefined, next: WebAnnotation | null, id: string) {
  const rest = (list ?? []).filter((item) => item.id !== id);
  return next === null ? rest : [...rest, next].sort((a, b) => a.created.localeCompare(b.created));
}

export function useSaveAnnotation(
  publicationId: number,
): UseMutationResult<unknown, Error, WebAnnotation> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (annotation: WebAnnotation) =>
      api.put(annotationPath(annotation.id), toDocument(annotation)),
    onMutate: (annotation) => {
      client.setQueryData<WebAnnotation[]>(key(publicationId), (list) =>
        replace(list, annotation, annotation.id),
      );
    },
    onSettled: () => client.invalidateQueries({ queryKey: key(publicationId) }),
  });
}

export function useDeleteAnnotation(
  publicationId: number,
): UseMutationResult<unknown, Error, string> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => api.delete(annotationPath(id)),
    onMutate: (id) => {
      client.setQueryData<WebAnnotation[]>(key(publicationId), (list) => replace(list, null, id));
    },
    onSettled: () => client.invalidateQueries({ queryKey: key(publicationId) }),
  });
}
