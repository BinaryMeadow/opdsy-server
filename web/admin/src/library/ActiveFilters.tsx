import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { useWebLibraries } from './api';
import styles from './browse.module.css';
import { useStatusLabels } from './Filters';
import type { BrowseState, FilterKey } from './query';
import { activeFilters, clearFilters, withFilter } from './query';
import type { WebFacets, WebLibrarySummary } from './types';

function facetLabel(
  facets: WebFacets | undefined,
  libraries: WebLibrarySummary[] | undefined,
  key: FilterKey,
  value: string,
): string | undefined {
  if (key === 'library') {
    const library = libraries?.find((item) => String(item.id) === value);
    if (library !== undefined) {
      return library.name;
    }
  }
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
  return found?.label;
}

interface ActiveProps {
  state: BrowseState;
  facets: WebFacets | undefined;
  settled: boolean;
  onChange: (state: BrowseState) => void;
}

export function ActiveFilters({ state, facets, settled, onChange }: ActiveProps): ReactNode {
  const { t } = useTranslation();
  const statusLabels = useStatusLabels();
  const libraries = useWebLibraries(state.library !== null);
  const active = activeFilters(state);
  if (active.length === 0) {
    return null;
  }
  const resolve = (key: FilterKey): string | undefined => {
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
    return facetLabel(facets, libraries.data, key, value);
  };
  const label = (key: FilterKey): string => resolve(key) ?? String(state[key]);
  const shown = settled ? active : active.filter((key) => resolve(key) !== undefined);
  return (
    <ul className={styles.active} aria-label={t('library.filters.active')}>
      {shown.map((key) => (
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
