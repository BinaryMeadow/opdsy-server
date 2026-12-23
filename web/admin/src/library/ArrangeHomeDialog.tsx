import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction } from './collectionsApi';
import dialogStyles from '../components/ConfirmDialog.module.css';
import { ErrorMessage } from '../components/Feedback';
import { moveItem } from '../pages/collectionOrder';
import { MoveButtons } from './MoveButtons';
import { CollectionDialog } from './CollectionDialog';
import ui from '../styles/ui.module.css';
import styles from './collections.module.css';
import type { WebCollectionSummary } from './types';

interface HomeRow {
  id: number;
  name: string;
  on: boolean;
}

function homeRows(collections: readonly WebCollectionSummary[]): HomeRow[] {
  const shown = collections
    .filter((item) => item.showOnHome)
    .sort((a, b) => (a.homeOrder ?? 0) - (b.homeOrder ?? 0));
  const hidden = collections.filter((item) => !item.showOnHome);
  return [...shown, ...hidden].map((item) => ({
    id: item.id,
    name: item.name,
    on: item.showOnHome,
  }));
}

function ArrangeBody({
  collections,
  titleId,
  onClose,
}: {
  collections: readonly WebCollectionSummary[];
  titleId: string;
  onClose: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  const [rows, setRows] = useState(() => homeRows(collections));
  const [announcement, setAnnouncement] = useState('');
  const move = (from: number, to: number): void => {
    const row = rows[from];
    if (row === undefined) {
      return;
    }
    setRows(moveItem(rows, from, to));
    setAnnouncement(
      t('library.arrange.moved', { name: row.name, position: to + 1, count: rows.length }),
    );
  };
  return (
    <div className={ui.stack}>
      <div>
        <h2 id={titleId}>{t('library.arrange.title')}</h2>
        <p className={ui.hint}>{t('library.arrange.description')}</p>
      </div>
      <ol className={styles.arrange}>
        {rows.map((row, index) => (
          <li key={row.id} className={styles.arrangeRow}>
            <label className={styles.arrangeLabel}>
              <input
                type="checkbox"
                checked={row.on}
                onChange={(event) => {
                  const on = event.target.checked;
                  setRows(rows.map((item) => (item.id === row.id ? { ...item, on } : item)));
                }}
              />
              <span>{row.name}</span>
            </label>
            <MoveButtons name={row.name} index={index} count={rows.length} onMove={move} />
          </li>
        ))}
      </ol>
      <p className={ui.visuallyHidden} aria-live="polite">
        {announcement}
      </p>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <div className={dialogStyles.actions}>
        <button type="button" className={ui.button} onClick={onClose}>
          {t('common.cancel')}
        </button>
        <button
          type="button"
          className={ui.primary}
          disabled={action.isPending}
          onClick={() => {
            action.mutate(
              { kind: 'home', ids: rows.filter((row) => row.on).map((row) => row.id) },
              { onSuccess: onClose },
            );
          }}
        >
          {t('common.save')}
        </button>
      </div>
    </div>
  );
}

/** Chooses which collections appear on Home, and in what order. */
export function ArrangeHomeDialog({
  open,
  collections,
  onClose,
}: {
  open: boolean;
  collections: readonly WebCollectionSummary[];
  onClose: () => void;
}): ReactNode {
  return (
    <CollectionDialog open={open} onClose={onClose}>
      {(titleId) => <ArrangeBody collections={collections} titleId={titleId} onClose={onClose} />}
    </CollectionDialog>
  );
}
