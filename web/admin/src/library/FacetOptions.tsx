import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import { useDebounced } from '../hooks/useDebounced';
import type { SearchableFacet } from './api';
import { FACET_PAGE, useFacetPages } from './api';
import styles from './filterBar.module.css';
import browse from './browse.module.css';
import lib from './library.module.css';
import type { BrowseState } from './query';
import type { WebFacetValue } from './types';

const VISIBLE = 8;

export interface OptionsProps {
  values: readonly WebFacetValue[];
  active: string | null;
  onPick: (value: string | null) => void;
}

interface PagingProps {
  hasMore?: boolean;
  loadingMore?: boolean;
  onMore?: () => void;
}

export function FacetOptions({
  values,
  active,
  onPick,
  hasMore = false,
  loadingMore = false,
  onMore,
}: OptionsProps & PagingProps): ReactNode {
  const { t } = useTranslation();
  const [expanded, setExpanded] = useState(false);
  const shown = expanded ? values : values.slice(0, VISIBLE);
  return (
    <>
      <ul className={styles.options}>
        {shown.map((value) => {
          const selected = value.value === active;
          return (
            <li key={value.value}>
              <button
                type="button"
                className={cx(styles.option, selected && styles.optionActive)}
                aria-pressed={selected}
                onClick={() => {
                  onPick(selected ? null : value.value);
                }}
              >
                <span className={styles.optionLabel}>{value.label}</span>
                {value.count < 0 ? null : (
                  <span className={lib.count}>{formatNumber(value.count)}</span>
                )}
              </button>
            </li>
          );
        })}
      </ul>
      {!expanded && (values.length > VISIBLE || hasMore) ? (
        <button
          type="button"
          className={browse.more}
          onClick={() => {
            setExpanded(true);
          }}
        >
          {t('library.filters.more')}
        </button>
      ) : null}
      {expanded && hasMore ? (
        <button
          type="button"
          className={browse.more}
          disabled={loadingMore}
          aria-busy={loadingMore}
          onClick={onMore}
        >
          {t('library.filters.more')}
        </button>
      ) : null}
      {expanded ? (
        <button
          type="button"
          className={browse.more}
          onClick={() => {
            setExpanded(false);
          }}
        >
          {t('library.filters.fewer')}
        </button>
      ) : null}
    </>
  );
}

interface SearchProps extends OptionsProps {
  kind: SearchableFacet;
  state: BrowseState;
}

function searchLabel(kind: SearchableFacet, t: TFunction): string {
  switch (kind) {
    case 'author':
      return t('library.filters.searchAuthors');
    case 'series':
      return t('library.filters.searchSeries');
    case 'tag':
      return t('library.filters.searchTags');
  }
}

interface MoreState {
  searching: boolean;
  paging: boolean;
  loaded: boolean;
  hasNextPage: boolean;
  count: number;
}

function morePages({ searching, paging, loaded, hasNextPage, count }: MoreState): boolean {
  if (searching) {
    return hasNextPage;
  }
  if (paging) {
    return !loaded || hasNextPage;
  }
  return count >= FACET_PAGE;
}

export function FacetSearch({ kind, state, values, active, onPick }: SearchProps): ReactNode {
  const { t } = useTranslation();
  const [term, setTerm] = useState('');
  const debounced = useDebounced(term, 250);
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => {
    input.current?.focus();
  }, []);
  const searching = term.trim() !== '';
  const searched = debounced.trim() !== '';
  const [paging, setPaging] = useState(false);
  const pages = useFacetPages(kind, state, debounced, paging);
  const loaded = pages.data?.pages.flat() ?? [];
  const shown = searching ? loaded : [...values, ...(paging ? loaded : [])];
  const hasMore = morePages({
    searching,
    paging,
    loaded: pages.data !== undefined,
    hasNextPage: pages.hasNextPage,
    count: values.length,
  });
  const label = searchLabel(kind, t);
  return (
    <>
      <div className={styles.search}>
        <Icon name="search" size={16} className={styles.searchIcon} />
        <input
          type="search"
          className={styles.searchInput}
          value={term}
          placeholder={label}
          aria-label={label}
          ref={input}
          onChange={(event) => {
            setTerm(event.target.value);
          }}
        />
      </div>
      <SearchStatus
        searching={searching}
        pending={pages.isFetching || term !== debounced}
        empty={shown.length === 0}
      />
      <FacetOptions
        values={shown}
        active={active}
        onPick={onPick}
        hasMore={hasMore}
        loadingMore={pages.isFetching}
        onMore={() => {
          if (!searched && !paging) {
            setPaging(true);
          } else {
            void pages.fetchNextPage();
          }
        }}
      />
    </>
  );
}

function SearchStatus({
  searching,
  pending,
  empty,
}: {
  searching: boolean;
  pending: boolean;
  empty: boolean;
}): ReactNode {
  const { t } = useTranslation();
  if (!searching || !empty) {
    return null;
  }
  return (
    <p className={styles.status} role="status">
      {pending ? t('library.filters.searching') : t('library.filters.noMatches')}
    </p>
  );
}
