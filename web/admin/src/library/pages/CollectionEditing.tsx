import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction } from '../collectionsApi';
import { ErrorMessage } from '../../components/Feedback';
import { Icon } from '../../components/Icon';
import { moveItem } from '../../pages/collectionOrder';
import { MoveButtons } from '../MoveButtons';
import ui from '../../styles/ui.module.css';
import styles from '../collections.module.css';
import type { WebCard } from '../types';

export function SelectBar({
  collectionId,
  selected,
  onDone,
}: {
  collectionId: number;
  selected: ReadonlySet<number>;
  onDone: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  return (
    <div className={styles.modeBar} role="region" aria-label={t('library.collection.selection')}>
      <span aria-live="polite">{t('library.bulk.selected', { count: selected.size })}</span>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <span className={styles.toolbarGroup}>
        <button type="button" className={ui.button} onClick={onDone}>
          {t('common.cancel')}
        </button>
        <button
          type="button"
          className={ui.danger}
          disabled={selected.size === 0 || action.isPending}
          onClick={() => {
            action.mutate(
              { kind: 'remove', id: collectionId, publicationIds: [...selected] },
              { onSuccess: onDone },
            );
          }}
        >
          <Icon name="trash" size={18} />
          {t('library.collection.removeSelected', { count: selected.size })}
        </button>
      </span>
    </div>
  );
}

export function ReorderList({
  collectionId,
  cards,
  offset,
  onDone,
}: {
  collectionId: number;
  cards: readonly WebCard[];
  offset: number;
  onDone: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  const [items, setItems] = useState(() => [...cards]);
  const [announcement, setAnnouncement] = useState('');
  const move = (from: number, to: number): void => {
    const card = items[from];
    if (card === undefined) {
      return;
    }
    setItems(moveItem(items, from, to));
    setAnnouncement(
      t('library.arrange.moved', {
        name: card.title,
        position: offset + to + 1,
        count: offset + items.length,
      }),
    );
  };
  const changed = items.some((card, index) => card.id !== cards[index]?.id);
  return (
    <>
      <p className={ui.hint}>{t('library.collection.reorderHint')}</p>
      <ol className={styles.reorder}>
        {items.map((card, index) => (
          <li key={card.id} className={styles.reorderRow}>
            <span className={styles.position}>{offset + index + 1}</span>
            <span className={styles.thumb} aria-hidden="true">
              {card.cover === null ? null : <img src={card.cover} alt="" loading="lazy" />}
            </span>
            <span className={styles.reorderText}>
              <strong>{card.title}</strong>
              <span className={ui.hint}>
                {card.authors.map((author) => author.name).join(', ')}
              </span>
            </span>
            <MoveButtons name={card.title} index={index} count={items.length} onMove={move} />
          </li>
        ))}
      </ol>
      <p className={ui.visuallyHidden} aria-live="polite">
        {announcement}
      </p>
      <div className={styles.modeBar}>
        {action.isError ? <ErrorMessage error={action.error} /> : <span />}
        <span className={styles.toolbarGroup}>
          <button type="button" className={ui.button} onClick={onDone}>
            {t('common.cancel')}
          </button>
          <button
            type="button"
            className={ui.primary}
            disabled={!changed || action.isPending}
            onClick={() => {
              action.mutate(
                {
                  kind: 'reorder',
                  id: collectionId,
                  publicationIds: items.map((card) => card.id),
                },
                { onSuccess: onDone },
              );
            }}
          >
            {t('library.collection.saveOrder')}
          </button>
        </span>
      </div>
    </>
  );
}
