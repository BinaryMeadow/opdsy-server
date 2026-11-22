import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';

export interface DictionaryPack {
  id: string;
  language: string;
  name: string;
  version: string;
  source: string;
  licence: string;
  bytes: number;
  installed: boolean;
  installedVersion: string | null;
  attribution: string | null;
  entryCount: number | null;
}

const KEY = ['dictionaries'] as const;

function packPath(id: string): string {
  return `/api/admin/dictionaries/${encodeURIComponent(id)}`;
}

export function useDictionaries(): UseQueryResult<DictionaryPack[]> {
  return useQuery({
    queryKey: KEY,
    queryFn: () => api.get<DictionaryPack[]>('/api/admin/dictionaries'),
  });
}

export function useInstallDictionary(): UseMutationResult<DictionaryPack, Error, string> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => api.post<DictionaryPack>(packPath(id)),
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: KEY });
      await client.invalidateQueries({ queryKey: ['library', 'dictionary'] });
    },
  });
}

export function useRemoveDictionary(): UseMutationResult<unknown, Error, string> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => api.delete(packPath(id)),
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: KEY });
      await client.invalidateQueries({ queryKey: ['library', 'dictionary'] });
    },
  });
}
