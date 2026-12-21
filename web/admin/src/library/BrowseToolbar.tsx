import type { ReactNode } from 'react';
import { useEffect, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { useDebounced } from '../hooks/useDebounced';
import { PAGE_SIZES, usePageSize, usePreferences } from '../store/preferences';
import ui from '../styles/ui.module.css';
import styles from './browse.module.css';
import type { BrowseState, Sort } from './query';
import { SORTS } from './query';

interface SearchProps {
  value: string;
  folders: boolean;
  onSearch: (value: string) => void;
}

function SearchBox({ value, folders, onSearch }: SearchProps): ReactNode {
  const { t } = useTranslation();
  const [text, setText] = useState(value);
  const [synced, setSynced] = useState(value);
  if (value !== synced) {
    setSynced(value);
    setText(value);
  }
  const debounced = useDebounced(text, 350);
  useEffect(() => {
    if (debounced === text && debounced !== value) {
      onSearch(debounced);
    }
  }, [debounced, text, value, onSearch]);
  return (
    <div className={styles.searchBox}>
      <Icon name="search" size={18} className={styles.searchIcon} />
      <input
        type="search"
        className={styles.searchInput}
        aria-label={t('library.search.label')}
        placeholder={
          folders ? t('library.search.folderPlaceholder') : t('library.search.placeholder')
        }
        value={text}
        onChange={(event) => {
          setText(event.target.value);
        }}
      />
    </div>
  );
}

function PageSizeSelect({ onChange }: { onChange: () => void }): ReactNode {
  const { t } = useTranslation();
  const id = useId();
  const pageSize = usePageSize();
  const setPageSize = usePreferences((state) => state.setPageSize);
  return (
    <>
      <label htmlFor={id} className={ui.visuallyHidden}>
        {t('library.pageSize.label')}
      </label>
      <select
        id={id}
        className={styles.select}
        value={pageSize}
        onChange={(event) => {
          setPageSize(Number(event.target.value));
          onChange();
        }}
      >
        {PAGE_SIZES.map((size) => (
          <option key={size} value={size}>
            {t('library.pageSize.option', { count: size })}
          </option>
        ))}
      </select>
    </>
  );
}

interface ToolbarProps {
  state: BrowseState;
  total: number | undefined;
  filtersOpen: boolean;
  filtersId: string;
  folders?: boolean;
  onChange: (state: BrowseState) => void;
  onToggleFilters: () => void;
}

export function BrowseToolbar({
  state,
  total,
  filtersOpen,
  filtersId,
  folders = false,
  onChange,
  onToggleFilters,
}: ToolbarProps): ReactNode {
  const { t } = useTranslation();
  const sortId = useId();
  const labels: Record<Sort, string> = {
    relevance: t('library.sort.relevance'),
    title: t('library.sort.title'),
    author: t('library.sort.author'),
    added: t('library.sort.added'),
    published: t('library.sort.published'),
    rating: t('library.sort.rating'),
    series: t('library.sort.series'),
  };
  const sorts = SORTS.filter((sort) => sort !== 'relevance' || state.q.trim() !== '');
  const sort = state.sort ?? (state.q.trim() === '' ? 'title' : 'relevance');
  const descending =
    (state.order ??
      (sort === 'added' || sort === 'published' || sort === 'rating' ? 'desc' : 'asc')) === 'desc';
  return (
    <div className={styles.toolbar}>
      <SearchBox
        value={state.q}
        folders={folders}
        onSearch={(q) => {
          onChange({ ...state, q, page: 1 });
        }}
      />
      <div className={styles.toolbarRow}>
        <button
          type="button"
          className={cx(styles.ghostButton, styles.filtersButton)}
          aria-expanded={filtersOpen}
          aria-controls={filtersId}
          onClick={onToggleFilters}
        >
          <Icon name="filter" size={16} />
          {t('library.filters.title')}
        </button>
        <span className={styles.total} aria-live="polite">
          {total === undefined ? null : t('library.browse.total', { count: total })}
        </span>
        <label htmlFor={sortId} className={ui.visuallyHidden}>
          {t('library.sort.label')}
        </label>
        <select
          id={sortId}
          className={styles.select}
          value={sort}
          onChange={(event) => {
            const next = SORTS.find((item) => item === event.target.value) ?? null;
            onChange({ ...state, sort: next, order: null, page: 1 });
          }}
        >
          {sorts.map((item) => (
            <option key={item} value={item}>
              {labels[item]}
            </option>
          ))}
        </select>
        <button
          type="button"
          className={styles.ghostButton}
          aria-label={descending ? t('library.sort.descending') : t('library.sort.ascending')}
          title={descending ? t('library.sort.descending') : t('library.sort.ascending')}
          onClick={() => {
            onChange({ ...state, order: descending ? 'asc' : 'desc', page: 1 });
          }}
        >
          <Icon name={descending ? 'sort-descending' : 'sort-ascending'} size={18} />
        </button>
        <PageSizeSelect
          onChange={() => {
            onChange({ ...state, page: 1 });
          }}
        />
        <div className={styles.segmented} role="group" aria-label={t('library.view.label')}>
          {(['grid', 'table'] as const).map((view) => (
            <button
              key={view}
              type="button"
              className={cx(styles.segment, state.view === view && styles.segmentActive)}
              aria-pressed={state.view === view}
              onClick={() => {
                onChange({ ...state, view });
              }}
            >
              <Icon name={view === 'grid' ? 'grid' : 'list'} size={16} />
              <span>{view === 'grid' ? t('library.view.grid') : t('library.view.table')}</span>
            </button>
          ))}
        </div>
      </div>
    </div>
  );
}
