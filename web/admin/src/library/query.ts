export const SORTS = ['relevance', 'title', 'author', 'added', 'published', 'series'] as const;
export const STATUSES = ['unread', 'reading', 'read'] as const;

export type Sort = (typeof SORTS)[number];
export type ReadStatus = (typeof STATUSES)[number];
export type View = 'grid' | 'table';

export interface BrowseState {
  q: string;
  library: number | null;
  format: string | null;
  author: number | null;
  series: number | null;
  tag: number | null;
  language: string | null;
  status: ReadStatus | null;
  collection: number | null;
  favourite: 'true' | null;
  folder: string | null;
  sort: Sort | null;
  order: 'asc' | 'desc' | null;
  page: number;
  view: View;
}

export const PAGE_SIZE = 48;

const NUMERIC = ['library', 'author', 'series', 'tag', 'collection'] as const;
type NumericKey = (typeof NUMERIC)[number];

export type FilterKey = NumericKey | 'format' | 'language' | 'status' | 'favourite';

function positive(value: string | null): number | null {
  if (value === null || !/^\d{1,9}$/.test(value)) {
    return null;
  }
  const parsed = Number(value);
  return parsed > 0 ? parsed : null;
}

function oneOf<T extends string>(values: readonly T[], value: string | null): T | null {
  return values.find((item) => item === value) ?? null;
}

function text(value: string | null): string | null {
  const trimmed = value?.trim() ?? '';
  return trimmed === '' ? null : trimmed.slice(0, 256);
}

function folderPath(value: string | null): string | null {
  const trimmed = (value ?? '').replace(/^\/+|\/+$/g, '');
  if (trimmed === '' || trimmed.length > 1024) {
    return null;
  }
  return trimmed.split('/').some((part) => part === '' || part === '.' || part === '..')
    ? null
    : trimmed;
}

export function parseBrowse(params: URLSearchParams): BrowseState {
  const numeric = Object.fromEntries(
    NUMERIC.map((key) => [key, positive(params.get(key))]),
  ) as Record<NumericKey, number | null>;
  return {
    q: (params.get('q') ?? '').slice(0, 256),
    ...numeric,
    format: text(params.get('format')),
    language: text(params.get('language')),
    status: oneOf(STATUSES, params.get('status')),
    favourite: params.get('favourite') === 'true' ? 'true' : null,
    folder: numeric.library === null ? null : folderPath(params.get('folder')),
    sort: oneOf(SORTS, params.get('sort')),
    order: oneOf(['asc', 'desc'] as const, params.get('order')),
    page: Math.max(1, positive(params.get('page')) ?? 1),
    view: params.get('view') === 'table' ? 'table' : 'grid',
  };
}

function entries(state: BrowseState): [string, string | number | null][] {
  return [
    ['q', state.q.trim()],
    ...NUMERIC.map((key): [string, number | null] => [key, state[key]]),
    ['format', state.format],
    ['language', state.language],
    ['status', state.status],
    ['favourite', state.favourite],
    ['folder', state.folder],
    ['sort', state.sort],
    ['order', state.order],
  ];
}

export function browseParams(state: BrowseState): URLSearchParams {
  const params = new URLSearchParams();
  for (const [key, value] of entries(state)) {
    if (value !== null && value !== '') {
      params.set(key, String(value));
    }
  }
  if (state.page > 1) {
    params.set('page', String(state.page));
  }
  if (state.view === 'table') {
    params.set('view', 'table');
  }
  return params;
}

export function apiQuery(state: BrowseState, skip: number, take: number): string {
  const params = new URLSearchParams();
  for (const [key, value] of entries(state)) {
    if (value !== null && value !== '') {
      params.set(key, String(value));
    }
  }
  params.set('skip', String(skip));
  params.set('take', String(take));
  return params.toString();
}

export function withFilter(
  state: BrowseState,
  key: FilterKey,
  value: string | number | null,
): BrowseState {
  const next = { ...state, page: 1, folder: key === 'library' ? null : state.folder };
  if (key === 'format' || key === 'language') {
    return { ...next, [key]: value === null ? null : String(value) };
  }
  if (key === 'favourite') {
    return { ...next, favourite: value === null ? null : 'true' };
  }
  if (key === 'status') {
    return { ...next, status: oneOf(STATUSES, value === null ? null : String(value)) };
  }
  return { ...next, [key]: positive(value === null ? null : String(value)) };
}

export function activeFilters(state: BrowseState): FilterKey[] {
  const keys: FilterKey[] = [...NUMERIC, 'format', 'language', 'status', 'favourite'];
  return keys.filter((key) => state[key] !== null);
}

export function clearFilters(state: BrowseState): BrowseState {
  return {
    ...state,
    library: null,
    format: null,
    author: null,
    series: null,
    tag: null,
    language: null,
    status: null,
    favourite: null,
    collection: null,
    folder: null,
    page: 1,
  };
}
