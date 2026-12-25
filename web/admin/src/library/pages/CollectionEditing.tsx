import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction } from '../collectionsApi';
import { ErrorMessage } from '../../components/Feedback';
import { Icon } from '../../components/Icon';
import ui from '../../styles/ui.module.css';
import styles from '../collections.module.css';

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
