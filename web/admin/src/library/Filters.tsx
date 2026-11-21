import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import type { BrowseState, FilterKey, ReadStatus } from './query';
import { STATUSES } from './query';
import styles from './browse.module.css';
import lib from './library.module.css';
import type { WebFacets, WebFacetValue } from './types';

interface GroupProps {
  title: string;
  name: FilterKey;
  values: readonly WebFacetValue[];
  active: string | null;
  onChange: (key: FilterKey, value: string | null) => void;
}

const VISIBLE = 8;

function FacetGroup({ title, name, values, active, onChange }: GroupProps): ReactNode {
  const { t } = useTranslation();
  const [expanded, setExpanded] = useState(false);
  if (values.length === 0) {
    return null;
  }
  const shown = expanded ? values : values.slice(0, VISIBLE);
  return (
    <details className={styles.group} open={active !== null || values.length <= VISIBLE}>
      <summary className={styles.groupTitle}>
        <span>{title}</span>
        <Icon name="chevron-down" size={16} className={styles.groupChevron} />
      </summary>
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
                  onChange(name, selected ? null : value.value);
                }}
              >
                <span className={styles.optionLabel}>{value.label}</span>
                <span className={lib.count}>{formatNumber(value.count)}</span>
              </button>
            </li>
          );
        })}
      </ul>
      {values.length > VISIBLE ? (
        <button
          type="button"
          className={styles.more}
          onClick={() => {
            setExpanded(!expanded);
          }}
        >
          {expanded ? t('library.filters.fewer') : t('library.filters.more')}
        </button>
      ) : null}
    </details>
  );
}

interface FiltersProps {
  state: BrowseState;
  facets: WebFacets | undefined;
  onChange: (key: FilterKey, value: string | null) => void;
}

function asText(value: number | string | null): string | null {
  return value === null ? null : String(value);
}

export function useStatusLabels(): Record<ReadStatus, string> {
  const { t } = useTranslation();
  return {
    unread: t('library.status.unread'),
    reading: t('library.status.reading'),
    read: t('library.status.read'),
  };
}

export function Filters({ state, facets, onChange }: FiltersProps): ReactNode {
  const { t } = useTranslation();
  const statusLabels = useStatusLabels();
  const statuses: WebFacetValue[] = STATUSES.map((status) => ({
    value: status,
    label: statusLabels[status],
    count: -1,
  }));
  const groups: [FilterKey, string, readonly WebFacetValue[]][] = [
    ['library', t('library.filters.library'), facets?.libraries ?? []],
    ['format', t('library.filters.format'), facets?.formats ?? []],
    ['author', t('library.filters.author'), facets?.authors ?? []],
    ['series', t('library.filters.series'), facets?.series ?? []],
    ['tag', t('library.filters.tag'), facets?.tags ?? []],
    ['language', t('library.filters.language'), facets?.languages ?? []],
  ];
  return (
    <div className={styles.filters}>
      <StatusGroup values={statuses} active={state.status} onChange={onChange} />
      {groups.map(([key, title, values]) => (
        <FacetGroup
          key={key}
          name={key}
          title={title}
          values={values}
          active={asText(state[key])}
          onChange={onChange}
        />
      ))}
    </div>
  );
}

interface StatusProps {
  values: readonly WebFacetValue[];
  active: string | null;
  onChange: (key: FilterKey, value: string | null) => void;
}

function StatusGroup({ values, active, onChange }: StatusProps): ReactNode {
  const { t } = useTranslation();
  return (
    <fieldset className={styles.statusGroup}>
      <legend className={styles.groupTitle}>{t('library.filters.status')}</legend>
      <div className={lib.chips}>
        {values.map((value) => {
          const selected = value.value === active;
          return (
            <button
              key={value.value}
              type="button"
              className={cx(lib.chip, selected && lib.chipActive)}
              aria-pressed={selected}
              onClick={() => {
                onChange('status', selected ? null : value.value);
              }}
            >
              {value.label}
            </button>
          );
        })}
      </div>
    </fieldset>
  );
}
