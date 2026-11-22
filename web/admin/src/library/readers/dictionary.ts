import { useQuery } from '@tanstack/react-query';
import type { UseQueryResult } from '@tanstack/react-query';
import { api } from '../../api/client';

export interface InstalledDictionary {
  id: string;
  language: string;
  name: string;
  source: string;
  licence: string;
  attribution: string;
}

export interface DefinitionSense {
  partOfSpeech: string;
  gloss: string;
  example: string | null;
  synonyms: string[] | null;
}

export interface Definition {
  word: string;
  queried: string | null;
  pronunciation: string | null;
  senses: DefinitionSense[];
  packId: string;
}

export interface DefinitionRequest {
  word: string;
  phrase: string | null;
}

export function useInstalledDictionary(): UseQueryResult<InstalledDictionary | null> {
  return useQuery({
    queryKey: ['library', 'dictionary'],
    queryFn: async () =>
      (await api.get<{ installed: InstalledDictionary | null }>('/api/library/dictionary'))
        .installed,
    staleTime: 5 * 60 * 1000,
  });
}

function definitionPath({ word, phrase }: DefinitionRequest): string {
  const query = new URLSearchParams({ word });
  if (phrase !== null) {
    query.set('phrase', phrase);
  }
  return `/api/library/dictionary/define?${query.toString()}`;
}

export function useDefinition(request: DefinitionRequest): UseQueryResult<Definition> {
  return useQuery({
    queryKey: ['library', 'dictionary', 'define', request.word, request.phrase],
    queryFn: () => api.get<Definition>(definitionPath(request)),
    retry: false,
    staleTime: Infinity,
  });
}
