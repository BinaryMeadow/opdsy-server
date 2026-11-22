import type { ReactNode, RefObject } from 'react';
import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import type { BrowseState, FilterKey, ReadStatus } from './query';
import { STATUSES } from './query';
import styles from './filterBar.module.css';
import lib from './library.module.css';
import type { WebFacets, WebFacetValue } from './types';

const VISIBLE = 8;

function useDismiss(
  ref: RefObject<HTMLDivElement | null>,
  open: boolean,
  close: (refocus: boolean) => void,
): void {
  useEffect(() => {
    if (!open) {
      return;
    }
    const onPointer = (event: PointerEvent): void => {
      if (!(event.target instanceof Node) || !ref.current?.contains(event.target)) {
        close(false);
      }
    };
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        close(true);
      }
    };
    document.addEventListener('pointerdown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('pointerdown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [ref, open, close]);
}

interface OptionsProps {
  values: readonly WebFacetValue[];
  active: string | null;
  onPick: (value: string | null) => void;
}

function FacetOptions({ values, active, onPick }: OptionsProps): ReactNode {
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
    </>
  );
}

interface GroupProps {
  title: string;
  name: FilterKey;
  values: readonly WebFacetValue[];
  active: string | null;
  onChange: (key: FilterKey, value: string | null) => void;
}

function FacetMenu({ title, name, values, active, onChange }: GroupProps): ReactNode {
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
  useDismiss(root, open, close);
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
          <FacetOptions
            values={values}
            active={active}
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
  const groups: [FilterKey, string, readonly WebFacetValue[]][] = [
    ['library', t('library.filters.library'), facets?.libraries ?? []],
    ['format', t('library.filters.format'), facets?.formats ?? []],
    ['author', t('library.filters.author'), facets?.authors ?? []],
    ['series', t('library.filters.series'), facets?.series ?? []],
    ['tag', t('library.filters.tag'), facets?.tags ?? []],
    ['language', t('library.filters.language'), facets?.languages ?? []],
  ];
  return (
    <div
      id={id}
      role="group"
      aria-label={t('library.filters.title')}
      className={cx(styles.bar, open && styles.barOpen)}
    >
      <StatusGroup active={state.status} onChange={onChange} />
      {groups.map(([key, title, values]) => (
        <FacetMenu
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
  active: string | null;
  onChange: (key: FilterKey, value: string | null) => void;
}

function StatusGroup({ active, onChange }: StatusProps): ReactNode {
  const { t } = useTranslation();
  const labels = useStatusLabels();
  return (
    <div role="group" aria-label={t('library.filters.status')} className={lib.chips}>
      {STATUSES.map((status) => {
        const selected = status === active;
        return (
          <button
            key={status}
            type="button"
            className={cx(lib.chip, selected && lib.chipActive)}
            aria-pressed={selected}
            onClick={() => {
              onChange('status', selected ? null : status);
            }}
          >
            {labels[status]}
          </button>
        );
      })}
    </div>
  );
}
