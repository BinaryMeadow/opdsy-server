import type { ReactNode, RefObject } from 'react';
import { useCallback, useId, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { useDismiss } from '../hooks/useDismiss';
import type { SearchableFacet } from './api';
import type { OptionsProps } from './FacetOptions';
import { FacetOptions, FacetSearch } from './FacetOptions';
import type { BrowseState, FilterKey, ReadStatus } from './query';
import { STATUSES } from './query';
import styles from './filterBar.module.css';
import type { WebFacets, WebFacetValue } from './types';

function usePanelAlignment(open: boolean): [RefObject<HTMLDivElement | null>, boolean] {
  const panel = useRef<HTMLDivElement>(null);
  const [alignEnd, setAlignEnd] = useState(false);
  useLayoutEffect(() => {
    if (!open || panel.current === null) {
      setAlignEnd(false);
      return;
    }
    const rect = panel.current.getBoundingClientRect();
    setAlignEnd(rect.right > document.documentElement.clientWidth || rect.left < 0);
  }, [open]);
  return [panel, alignEnd];
}

interface GroupProps {
  title: string;
  name: FilterKey;
  values: readonly WebFacetValue[];
  active: string | null;
  state: BrowseState;
  searchable: SearchableFacet | undefined;
  onChange: (key: FilterKey, value: string | null) => void;
}

function FacetMenu({
  title,
  name,
  values,
  active,
  state,
  searchable,
  onChange,
}: GroupProps): ReactNode {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const panelId = useId();
  const close = useCallback((refocus: boolean) => {
    setOpen(false);
    if (refocus) {
      trigger.current?.focus();
    }
  }, []);
  useDismiss(open, close, root);
  const [panel, alignEnd] = usePanelAlignment(open);
  if (values.length === 0) {
    return null;
  }
  const current = values.find((value) => value.value === active)?.label;
  return (
    <div ref={root} className={styles.facet}>
      <button
        ref={trigger}
        type="button"
        className={cx(styles.trigger, current !== undefined && styles.triggerActive)}
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => {
          setOpen(!open);
        }}
      >
        <span>{title}</span>
        {current === undefined ? null : <span className={styles.triggerValue}>{current}</span>}
        <Icon name="chevron-down" size={16} className={styles.chevron} />
      </button>
      {open ? (
        <div
          ref={panel}
          id={panelId}
          className={cx(styles.panel, alignEnd && styles.panelEnd)}
          role="group"
          aria-label={title}
        >
          <FacetPanelBody
            title={title}
            values={values}
            active={active}
            state={state}
            searchable={searchable}
            onPick={(value) => {
              onChange(name, value);
              close(true);
            }}
          />
        </div>
      ) : null}
    </div>
  );
}

interface BodyProps extends OptionsProps {
  title: string;
  state: BrowseState;
  searchable: SearchableFacet | undefined;
}

function FacetPanelBody({
  title,
  values,
  active,
  state,
  searchable,
  onPick,
}: BodyProps): ReactNode {
  if (searchable === undefined) {
    return <FacetOptions values={values} active={active} onPick={onPick} />;
  }
  return (
    <FacetSearch
      kind={searchable}
      title={title}
      state={state}
      values={values}
      active={active}
      onPick={onPick}
    />
  );
}

interface FiltersProps {
  id: string;
  open: boolean;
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

export function Filters({ id, open, state, facets, onChange }: FiltersProps): ReactNode {
  const { t } = useTranslation();
  const statusLabels = useStatusLabels();
  const statuses: WebFacetValue[] = STATUSES.map((status) => ({
    value: status,
    label: statusLabels[status],
    count: -1,
  }));
  const groups: [FilterKey, string, readonly WebFacetValue[], SearchableFacet | undefined][] = [
    ['status', t('library.filters.status'), statuses, undefined],
    ['library', t('library.filters.library'), facets?.libraries ?? [], undefined],
    ['format', t('library.filters.format'), facets?.formats ?? [], undefined],
    ['author', t('library.filters.author'), facets?.authors ?? [], 'author'],
    ['series', t('library.filters.series'), facets?.series ?? [], 'series'],
    ['tag', t('library.filters.tag'), facets?.tags ?? [], 'tag'],
    ['language', t('library.filters.language'), facets?.languages ?? [], undefined],
  ];
  return (
    <div
      id={id}
      role="group"
      aria-label={t('library.filters.title')}
      className={cx(styles.bar, open && styles.barOpen)}
    >
      {groups.map(([key, title, values, searchable]) => (
        <FacetMenu
          key={key}
          name={key}
          title={title}
          values={values}
          active={asText(state[key])}
          state={state}
          searchable={searchable}
          onChange={onChange}
        />
      ))}
    </div>
  );
}
