import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction } from './collectionsApi';
import { ErrorMessage, Status } from '../components/Feedback';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './browse.module.css';
import { CollectionSearch } from './CollectionSearch';
import type { BrowseState } from './query';

interface BulkBarProps {
  state: BrowseState;
  selected: ReadonlySet<number>;
  onClear: () => void;
}

function barClass(count: number): string | undefined {
  return count > 0 ? cx(styles.bulk, styles.bulkSticky) : styles.bulk;
}

export function BulkBar({ state, selected, onClear }: BulkBarProps): ReactNode {
  const { t } = useTranslation();
  const bulk = useCollectionAction();
  const [message, setMessage] = useState<string | null>(null);
  const ids = [...selected];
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
      <CollectionSearch
        busy={bulk.isPending}
        disabled={selected.size === 0}
        onAdd={(collection) => {
          collectionAction('add', collection.id);
        }}
      />
      {state.collection === null ? null : (
        <button
          type="button"
          className={ui.button}
          disabled={selected.size === 0 || bulk.isPending}
          onClick={() => {
            collectionAction('remove', state.collection);
          }}
        >
          <Icon name="trash" size={16} />
          {t('library.bulk.removeFromCollection')}
        </button>
      )}
      {bulk.isError ? <ErrorMessage error={bulk.error} /> : null}
      <Status tone="success" message={message} />
    </section>
  );
}
