import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionMatchRequest } from '../api/collections';
import { useAddMatching, useCollectionAction } from '../api/collections';
import { ErrorMessage } from '../components/Feedback';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';

const MAX_IDS = 500;

interface BulkAddProps {
  collectionId: number;
  pending: readonly number[];
  filters: CollectionMatchRequest;
  total: number;
  onDone: (message: string) => void;
}

export function CollectionBulkAdd({
  collectionId,
  pending,
  filters,
  total,
  onDone,
}: BulkAddProps): ReactNode {
  const { t } = useTranslation();
  const hintId = useId();
  const action = useCollectionAction();
  const matching = useAddMatching();
  const busy = action.isPending || matching.isPending;
  const error = action.error ?? matching.error;
  const batch = pending.slice(0, MAX_IDS);
  return (
    <div className={styles.stack}>
      <div className={styles.row}>
        <button
          type="button"
          className={styles.button}
          disabled={busy || batch.length === 0}
          onClick={() => {
            action.mutate(
              { kind: 'add', id: collectionId, publicationIds: batch },
              {
                onSuccess: () => {
                  onDone(t('collections.addedCount', { count: batch.length }));
                },
              },
            );
          }}
        >
          <Icon name="plus" size={16} />
          {t('collections.addSelected', { count: pending.length })}
        </button>
        <button
          type="button"
          className={styles.button}
          disabled={busy || total === 0}
          aria-describedby={hintId}
          onClick={() => {
            matching.mutate(
              { id: collectionId, request: filters },
              {
                onSuccess: (result) => {
                  onDone(
                    t('collections.addedMatching', {
                      added: result.added,
                      matched: result.matched,
                    }),
                  );
                },
              },
            );
          }}
        >
          <Icon name="plus" size={16} />
          {t('collections.addMatching', { count: total })}
        </button>
      </div>
      <p id={hintId} className={styles.hint}>
        {t('collections.addMatchingHint')}
      </p>
      {error === null ? null : <ErrorMessage error={error} />}
    </div>
  );
}
