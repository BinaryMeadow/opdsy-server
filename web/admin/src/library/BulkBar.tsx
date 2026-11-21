import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAdminCollections, useBulkCollection } from '../api/collections';
import { ErrorMessage, Status } from '../components/Feedback';
import { cx } from '../components/format';
import type { IconName } from '../components/Icon';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { fetchAll } from './api';
import styles from './browse.module.css';
import type { CSV_COLUMNS } from './csv';
import { downloadCsv, toCsv } from './csv';
import type { BrowseState } from './query';
import type { WebCard } from './types';

interface BulkAction {
  key: string;
  label: string;
  icon: IconName;
  needsSelection: boolean;
  run: () => Promise<void> | void;
}

interface BulkBarProps {
  state: BrowseState;
  selected: ReadonlySet<number>;
  cards: readonly WebCard[];
  onClear: () => void;
}

function useHeadings(): Record<(typeof CSV_COLUMNS)[number], string> {
  const { t } = useTranslation();
  return {
    id: t('library.csv.id'),
    title: t('library.table.title'),
    authors: t('library.table.authors'),
    series: t('library.table.series'),
    seriesPosition: t('library.csv.seriesPosition'),
    formats: t('library.table.format'),
    language: t('library.csv.language'),
    published: t('library.table.published'),
    added: t('library.table.added'),
    progress: t('library.csv.progress'),
  };
}

function barClass(count: number): string | undefined {
  return count > 0 ? cx(styles.bulk, styles.bulkSticky) : styles.bulk;
}

export function BulkBar({ state, selected, cards, onClear }: BulkBarProps): ReactNode {
  const { t } = useTranslation();
  const pickerId = useId();
  const collections = useAdminCollections('', 0, 100);
  const bulk = useBulkCollection();
  const headings = useHeadings();
  const [target, setTarget] = useState<number | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const ids = [...selected];
  const collectionId = target ?? collections.data?.items[0]?.id ?? null;
  const exportCards = async (all: boolean): Promise<void> => {
    const rows = all ? await fetchAll(state) : cards.filter((card) => selected.has(card.id));
    downloadCsv(all ? 'opdsy-library.csv' : 'opdsy-selection.csv', toCsv(rows, headings));
    setMessage(t('library.bulk.exported', { count: rows.length }));
  };
  const collectionAction = (kind: 'add' | 'remove', id: number | null): void => {
    if (id === null) {
      return;
    }
    bulk.mutate(
      { kind, id, publicationIds: ids },
      {
        onSuccess: () => {
          setMessage(
            kind === 'add'
              ? t('library.bulk.added', { count: ids.length })
              : t('library.bulk.removed', { count: ids.length }),
          );
          onClear();
        },
      },
    );
  };
  const actions: BulkAction[] = [
    {
      key: 'export-selected',
      label: t('library.bulk.exportSelected'),
      icon: 'download',
      needsSelection: true,
      run: () => exportCards(false),
    },
    {
      key: 'export-all',
      label: t('library.bulk.exportAll'),
      icon: 'download',
      needsSelection: false,
      run: () => exportCards(true),
    },
  ];
  if (state.collection !== null) {
    actions.unshift({
      key: 'remove',
      label: t('library.bulk.removeFromCollection'),
      icon: 'trash',
      needsSelection: true,
      run: () => {
        collectionAction('remove', state.collection);
      },
    });
  }
  return (
    <section className={barClass(selected.size)} aria-label={t('library.bulk.label')}>
      <span className={styles.bulkCount}>
        {t('library.bulk.selected', { count: selected.size })}
      </span>
      {selected.size > 0 ? (
        <button type="button" className={ui.ghost} onClick={onClear}>
          <Icon name="close" size={16} />
          {t('library.bulk.clear')}
        </button>
      ) : null}
      <span className={styles.bulkSpacer} />
      <span className={styles.bulkGroup}>
        <label htmlFor={pickerId} className={ui.visuallyHidden}>
          {t('library.bulk.collection')}
        </label>
        <select
          id={pickerId}
          className={styles.select}
          value={collectionId ?? ''}
          disabled={collections.data === undefined || collections.data.items.length === 0}
          onChange={(event) => {
            setTarget(Number(event.target.value));
          }}
        >
          {collections.data?.items.length === 0 ? (
            <option value="">{t('library.bulk.noCollections')}</option>
          ) : null}
          {collections.data?.items.map((item) => (
            <option key={item.id} value={item.id}>
              {item.name}
            </option>
          ))}
        </select>
        <button
          type="button"
          className={ui.button}
          disabled={selected.size === 0 || collectionId === null || bulk.isPending}
          onClick={() => {
            collectionAction('add', collectionId);
          }}
        >
          <Icon name="plus" size={16} />
          {t('library.bulk.addToCollection')}
        </button>
      </span>
      {actions.map((action) => (
        <button
          key={action.key}
          type="button"
          className={ui.button}
          disabled={(action.needsSelection && selected.size === 0) || bulk.isPending}
          onClick={() => {
            void action.run();
          }}
        >
          <Icon name={action.icon} size={16} />
          {action.label}
        </button>
      ))}
      {bulk.isError ? <ErrorMessage error={bulk.error} /> : null}
      <Status message={message} />
    </section>
  );
}
