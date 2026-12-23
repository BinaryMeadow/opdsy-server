import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction, useCollectionMemberships } from './collectionsApi';
import { ErrorMessage, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './browse.module.css';
import { CollectionSearch } from './CollectionSearch';
import type { WebNamed } from './types';

interface AddToCollectionProps {
  publicationId: number;
  collectionHref: (id: number) => string;
}

interface MembershipsProps {
  collections: readonly WebNamed[];
  collectionHref: (id: number) => string;
  busy: boolean;
  onRemove: (collection: WebNamed) => void;
}

function Memberships({ collections, collectionHref, busy, onRemove }: MembershipsProps): ReactNode {
  const { t } = useTranslation();
  if (collections.length === 0) {
    return <p className={ui.muted}>{t('library.picker.noMemberships')}</p>;
  }
  return (
    <ul className={styles.memberships}>
      {collections.map((collection) => (
        <li key={collection.id}>
          <a href={collectionHref(collection.id)}>{collection.name}</a>
          <button
            type="button"
            className={ui.ghost}
            aria-label={t('library.picker.removeFrom', { name: collection.name })}
            disabled={busy}
            onClick={() => {
              onRemove(collection);
            }}
          >
            <Icon name="close" size={14} />
          </button>
        </li>
      ))}
    </ul>
  );
}

export function AddToCollection({
  publicationId,
  collectionHref,
}: AddToCollectionProps): ReactNode {
  const { t } = useTranslation();
  const memberships = useCollectionMemberships(publicationId);
  const action = useCollectionAction();
  const [message, setMessage] = useState<string | null>(null);
  const members = (memberships.data ?? []).filter((item) => item.contains);
  const memberIds = new Set(members.map((item) => item.id));
  return (
    <div className={ui.stack}>
      <Memberships
        collections={members}
        collectionHref={collectionHref}
        busy={action.isPending}
        onRemove={(collection) => {
          action.mutate(
            { kind: 'remove', id: collection.id, publicationIds: [publicationId] },
            {
              onSuccess: () => {
                setMessage(t('library.picker.removed', { name: collection.name }));
              },
            },
          );
        }}
      />
      <CollectionSearch
        exclude={memberIds}
        busy={action.isPending}
        onAdd={(collection) => {
          action.mutate(
            { kind: 'add', id: collection.id, publicationIds: [publicationId] },
            {
              onSuccess: () => {
                setMessage(t('library.picker.added', { name: collection.name }));
              },
            },
          );
        }}
      />
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <Status tone="success" message={message} />
    </div>
  );
}
