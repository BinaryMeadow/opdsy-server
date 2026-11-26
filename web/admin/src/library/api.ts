import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { ApiError, api } from '../api/client';
import { formatLabel } from './formats';
import type { ProgressionDocument } from './progression';
import { parseDocument } from './progression';
import type { BrowseState } from './query';
import { apiQuery } from './query';
import type {
  WebAudiobook,
  WebAuthor,
  WebCard,
  WebCollectionDetail,
  WebCollectionSummary,
  WebEpub,
  WebFacets,
  WebFacetValue,
  WebFolders,
  WebHome,
  WebRecommendation,
  WebLibrarySummary,
  WebListing,
  WebPage,
  WebPages,
  WebPublicationDetail,
} from './types';

const ROOT = '/api/library';

export function publicationPath(id: number, suffix = ''): string {
  return `${ROOT}/publications/${String(id)}${suffix}`;
}

export function useWebLibraries(enabled: boolean): UseQueryResult<WebLibrarySummary[]> {
  return useQuery({
    queryKey: ['library', 'libraries'],
    queryFn: () => api.get<WebLibrarySummary[]>(`${ROOT}/libraries`),
    enabled,
  });
}

export function useFolders(
  libraryId: number,
  path: string,
  enabled: boolean,
): UseQueryResult<WebFolders> {
  return useQuery({
    queryKey: ['library', 'folders', libraryId, path],
    queryFn: () =>
      api.get<WebFolders>(
        `${ROOT}/libraries/${String(libraryId)}/folders?${new URLSearchParams({ path }).toString()}`,
      ),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useHome(): UseQueryResult<WebHome> {
  return useQuery({
    queryKey: ['library', 'home'],
    queryFn: () => api.get<WebHome>(`${ROOT}/home`),
  });
}

export function useRecommendations(enabled: boolean): UseQueryResult<WebRecommendation[]> {
  return useQuery({
    queryKey: ['library', 'recommendations'],
    queryFn: () => api.get<WebRecommendation[]>(`${ROOT}/recommendations`),
    enabled,
  });
}

export function folderFavouritePath(libraryId: number, path: string): string {
  const segments = path
    .split('/')
    .filter((segment) => segment !== '')
    .map((segment) => encodeURIComponent(segment));
  return `${ROOT}/favourites/folders/${String(libraryId)}/${segments.join('/')}`;
}

export function useFolderFavourite(
  libraryId: number,
  path: string,
): UseMutationResult<unknown, Error, boolean> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (favourite: boolean) =>
      favourite
        ? api.put(folderFavouritePath(libraryId, path))
        : api.delete(folderFavouritePath(libraryId, path)),
    onSuccess: () => client.invalidateQueries({ queryKey: ['library'] }),
  });
}

export function useBrowse(
  state: BrowseState,
  skip: number,
  take: number,
  { direct = false, enabled = true }: { direct?: boolean; enabled?: boolean } = {},
): UseQueryResult<WebPage<WebCard>> {
  const query = `${apiQuery(state, skip, take)}${direct ? '&direct=true' : ''}`;
  return useQuery({
    queryKey: ['library', 'publications', query],
    queryFn: () => api.get<WebPage<WebCard>>(`${ROOT}/publications?${query}`),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export function useFacets(state: BrowseState): UseQueryResult<WebFacets> {
  const query = apiQuery({ ...state, sort: null, order: null }, 0, 1);
  return useQuery({
    queryKey: ['library', 'facets', query],
    queryFn: async () => {
      const facets = await api.get<WebFacets>(`${ROOT}/facets?${query}`);
      return {
        ...facets,
        formats: facets.formats.map((item) => ({ ...item, label: formatLabel(item.value) })),
      };
    },
    placeholderData: keepPreviousData,
    staleTime: 60_000,
  });
}

export type SearchableFacet = 'author' | 'series' | 'tag';

export function useFacetSearch(
  kind: SearchableFacet,
  state: BrowseState,
  term: string,
): UseQueryResult<WebFacetValue[]> {
  const query = apiQuery({ ...state, sort: null, order: null }, 0, 1);
  const trimmed = term.trim();
  return useQuery({
    queryKey: ['library', 'facets', kind, query, trimmed],
    queryFn: () =>
      api.get<WebFacetValue[]>(
        `${ROOT}/facets/${kind}?${query}&term=${encodeURIComponent(trimmed)}`,
      ),
    enabled: trimmed !== '',
    placeholderData: keepPreviousData,
    staleTime: 60_000,
  });
}

export function usePublication(id: number): UseQueryResult<WebPublicationDetail> {
  return useQuery({
    queryKey: ['library', 'publication', id],
    queryFn: () => api.get<WebPublicationDetail>(publicationPath(id)),
  });
}

function listing<T extends WebListing>(kind: string, id: number, skip: number, take: number) {
  return {
    queryKey: ['library', kind, id, skip, take],
    queryFn: () =>
      api.get<T>(`${ROOT}/${kind}/${String(id)}?skip=${String(skip)}&take=${String(take)}`),
    placeholderData: keepPreviousData,
  };
}

export function useSeries(id: number, skip: number, take: number): UseQueryResult<WebListing> {
  return useQuery(listing<WebListing>('series', id, skip, take));
}

export function useAuthor(id: number, skip: number, take: number): UseQueryResult<WebAuthor> {
  return useQuery(listing<WebAuthor>('authors', id, skip, take));
}

export function useCollections(): UseQueryResult<WebCollectionSummary[]> {
  return useQuery({
    queryKey: ['library', 'collections'],
    queryFn: () => api.get<WebCollectionSummary[]>(`${ROOT}/collections`),
  });
}

export function useCollection(
  id: number,
  skip: number,
  take: number,
): UseQueryResult<WebCollectionDetail> {
  return useQuery(listing<WebCollectionDetail>('collections', id, skip, take));
}

export function usePages(id: number, enabled: boolean): UseQueryResult<WebPages> {
  return useQuery({
    queryKey: ['library', 'pages', id],
    queryFn: () => api.get<WebPages>(publicationPath(id, '/pages')),
    enabled,
    staleTime: Infinity,
  });
}

export function useAudiobook(id: number, enabled: boolean): UseQueryResult<WebAudiobook> {
  return useQuery({
    queryKey: ['library', 'audiobook', id],
    queryFn: () => api.get<WebAudiobook>(publicationPath(id, '/audiobook')),
    enabled,
    staleTime: Infinity,
  });
}

export function useEpub(id: number, enabled: boolean): UseQueryResult<WebEpub> {
  return useQuery({
    queryKey: ['library', 'epub', id],
    queryFn: () => api.get<WebEpub>(publicationPath(id, '/epub')),
    enabled,
    staleTime: Infinity,
  });
}

async function readProgression(id: number): Promise<ProgressionDocument | null> {
  const response = await fetch(publicationPath(id, '/progression'), {
    credentials: 'same-origin',
    cache: 'no-store',
    headers: { Accept: 'application/opds-progression+json' },
  });
  if (!response.ok) {
    throw new ApiError(response.status);
  }
  return parseDocument(await response.text());
}

export function useProgression(id: number): UseQueryResult<ProgressionDocument | null> {
  return useQuery({
    queryKey: ['library', 'progression', id],
    queryFn: () => readProgression(id),
    staleTime: 0,
    gcTime: 0,
  });
}

export function useFavourite(id: number): UseMutationResult<unknown, Error, boolean> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (favourite: boolean) =>
      favourite
        ? api.put(publicationPath(id, '/favourite'))
        : api.delete(publicationPath(id, '/favourite')),
    onSuccess: () => client.invalidateQueries({ queryKey: ['library'] }),
  });
}

export function useMarkProgress(
  id: number,
): UseMutationResult<unknown, Error, ProgressionDocument | null> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (document: ProgressionDocument | null) =>
      document === null
        ? api.delete(publicationPath(id, '/progression'))
        : api.put(publicationPath(id, '/progression'), document),
    onSuccess: () => client.invalidateQueries({ queryKey: ['library'] }),
  });
}
