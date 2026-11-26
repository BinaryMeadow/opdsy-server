import type { ReactNode } from 'react';
import { useCallback, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { isAdmin, useSession } from '../../api/session';
import { EmptyState } from '../../components/EmptyState';
import { ErrorMessage, Loading } from '../../components/Feedback';
import { Icon } from '../../components/Icon';
import { Pager } from '../../components/Pager';
import ui from '../../styles/ui.module.css';
import { useBrowse, useFacets } from '../api';
import { RandomBackdrop } from '../Backdrop';
import { BookTable } from '../BookTable';
import { BrowseToolbar } from '../BrowseToolbar';
import styles from '../browse.module.css';
import { BulkBar } from '../BulkBar';
import { BookGrid } from '../Cards';
import { Filters, useStatusLabels } from '../Filters';
import { FolderBar, useFolderView } from '../FolderBar';
import { LibraryPage } from '../LibraryPage';
import type { BrowseState, FilterKey } from '../query';
import { activeFilters, browseParams, clearFilters, parseBrowse, withFilter } from '../query';
import type { WebFacets } from '../types';
import { withIds } from '../../hooks/selection';
import { usePageSize } from '../../store/preferences';

function useSelection(): [
  Set<number>,
  (id: number) => void,
  (ids: number[], on: boolean) => void,
  () => void,
] {
  const [selected, setSelected] = useState<Set<number>>(() => new Set());
  const toggle = useCallback((id: number) => {
    setSelected((current) => {
      const next = new Set(current);
      if (!next.delete(id)) {
        next.add(id);
      }
      return next;
    });
  }, []);
  const toggleAll = useCallback((ids: number[], on: boolean) => {
    setSelected((current) => withIds(current, ids, on));
  }, []);
  const clear = useCallback(() => {
    setSelected(new Set());
  }, []);
  return [selected, toggle, toggleAll, clear];
}

function facetLabel(facets: WebFacets | undefined, key: FilterKey, value: string): string {
  const groups: Partial<Record<FilterKey, keyof WebFacets>> = {
    library: 'libraries',
    format: 'formats',
    author: 'authors',
    series: 'series',
    tag: 'tags',
    language: 'languages',
  };
  const group = groups[key];
  const found =
    group === undefined ? undefined : facets?.[group].find((item) => item.value === value);
  return found?.label ?? value;
}

interface ActiveProps {
  state: BrowseState;
  facets: WebFacets | undefined;
  onChange: (state: BrowseState) => void;
}

function ActiveFilters({ state, facets, onChange }: ActiveProps): ReactNode {
  const { t } = useTranslation();
  const statusLabels = useStatusLabels();
  const active = activeFilters(state);
  if (active.length === 0) {
    return null;
  }
  const label = (key: FilterKey): string => {
    const value = String(state[key]);
    if (key === 'status' && state.status !== null) {
      return statusLabels[state.status];
    }
    if (key === 'favourite') {
      return t('library.filters.favourites');
    }
    if (key === 'collection') {
      return t('library.filters.inCollection');
    }
    return facetLabel(facets, key, value);
  };
  return (
    <ul className={styles.active} aria-label={t('library.filters.active')}>
      {active.map((key) => (
        <li key={key}>
          <button
            type="button"
            className={styles.activeChip}
            aria-label={t('library.filters.remove', { name: label(key) })}
            onClick={() => {
              onChange(withFilter(state, key, null));
            }}
          >
            <span>{label(key)}</span>
            <Icon name="close" size={14} />
          </button>
        </li>
      ))}
      <li>
        <button
          type="button"
          className={ui.ghost}
          onClick={() => {
            onChange(clearFilters(state));
          }}
        >
          {t('library.filters.clear')}
        </button>
      </li>
    </ul>
  );
}

interface SelectionProps {
  selected: ReadonlySet<number>;
  toggle: (id: number) => void;
  toggleAll: (ids: number[], on: boolean) => void;
}

interface ResultsProps {
  results: ReturnType<typeof useBrowse>;
  view: BrowseState['view'];
  selection: SelectionProps | undefined;
  hasFolders: boolean;
}

function BrowseResults({ results, view, selection, hasFolders }: ResultsProps): ReactNode {
  const { t } = useTranslation();
  const cards = results.data?.items ?? [];
  if (results.isError) {
    return (
      <ErrorMessage
        error={results.error}
        onRetry={() => {
          void results.refetch();
        }}
      />
    );
  }
  if (results.isPending) {
    return <Loading lines={6} />;
  }
  if (cards.length === 0) {
    if (hasFolders) {
      return null;
    }
    return (
      <EmptyState
        icon="search"
        title={t('library.browse.emptyTitle')}
        message={t('library.browse.emptyMessage')}
      />
    );
  }
  if (view === 'grid') {
    return <BookGrid cards={cards} />;
  }
  return (
    <BookTable
      cards={cards}
      selected={selection?.selected}
      onToggle={selection?.toggle}
      onToggleAll={selection?.toggleAll}
    />
  );
}

function useBrowseResults(state: BrowseState, skip: number, take: number) {
  const folderView = useFolderView(state);
  const results = useBrowse(state, skip, take, {
    direct: folderView.browsing,
    enabled: folderView.ready,
  });
  const folders = folderView.browsing ? folderView.folders : [];
  const folderCount = folders.reduce((sum, folder) => sum + folder.count, 0);
  const items = results.data?.items ?? [];
  return {
    folderView,
    results,
    hasFolders: folders.length > 0,
    total: results.data === undefined ? undefined : results.data.total + folderCount,
    covers: [...items.map((card) => card.cover), ...folders.map((folder) => folder.cover)],
  };
}

export function BrowsePage(): ReactNode {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const state = parseBrowse(params);
  const pageSize = usePageSize();
  const skip = (state.page - 1) * pageSize;
  const { folderView, results, hasFolders, total, covers } = useBrowseResults(
    state,
    skip,
    pageSize,
  );
  const facets = useFacets(state);
  const session = useSession();
  const admin = isAdmin(session.data);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const filtersId = useId();
  const [selected, toggle, toggleAll, clear] = useSelection();
  const update = useCallback(
    (next: BrowseState) => {
      setParams(browseParams(next), { replace: next.q !== state.q });
    },
    [setParams, state.q],
  );
  const selectable = admin && state.view === 'table';
  return (
    <LibraryPage title={t('library.browse.title')}>
      <RandomBackdrop area="browse" covers={covers} />
      <BrowseToolbar
        state={state}
        total={total}
        filtersOpen={filtersOpen}
        filtersId={filtersId}
        onChange={update}
        onToggleFilters={() => {
          setFiltersOpen(!filtersOpen);
        }}
      />
      <Filters
        id={filtersId}
        open={filtersOpen}
        state={state}
        facets={facets.data}
        onChange={(key, value) => {
          update(withFilter(state, key, value));
        }}
      />
      <ActiveFilters state={state} facets={facets.data} onChange={update} />
      <div className={styles.results} aria-busy={results.isFetching}>
        <FolderBar state={state} view={folderView} />
        {selectable ? <BulkBar state={state} selected={selected} onClear={clear} /> : null}
        <BrowseResults
          results={results}
          view={state.view}
          selection={selectable ? { selected, toggle, toggleAll } : undefined}
          hasFolders={hasFolders}
        />
        <Pager
          total={results.data?.total ?? 0}
          skip={skip}
          take={pageSize}
          onChange={(next) => {
            update({ ...state, page: Math.floor(next / pageSize) + 1 });
            window.scrollTo({ top: 0 });
          }}
        />
      </div>
    </LibraryPage>
  );
}
