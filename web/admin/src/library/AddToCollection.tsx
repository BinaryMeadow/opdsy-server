import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionSummary } from '../api/collections';
import {
  useAdminCollections,
  useCollectionAction,
  usePublicationCollections,
} from '../api/collections';
import { ErrorMessage, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './browse.module.css';

interface AddToCollectionProps {
  publicationId: number;
  collectionHref: (id: number) => string;
}

interface MembershipsProps {
  collections: readonly CollectionSummary[];
  collectionHref: (id: number) => string;
  busy: boolean;
  onRemove: (collection: CollectionSummary) => void;
}

function Memberships({ collections, collectionHref, busy, onRemove }: MembershipsProps): ReactNode {
  const { t } = useTranslation();
  if (collections.length === 0) {
    return <p className={ui.muted}>{t('collections.noMemberships')}</p>;
  }
  return (
    <ul className={styles.memberships}>
      {collections.map((collection) => (
        <li key={collection.id}>
          <a href={collectionHref(collection.id)}>{collection.name}</a>
          <button
            type="button"
            className={ui.ghost}
            aria-label={t('collections.removeFrom', { name: collection.name })}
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

interface PickerProps {
  options: readonly CollectionSummary[];
  busy: boolean;
  onAdd: (collection: CollectionSummary) => void;
}

function CollectionPicker({ options, busy, onAdd }: PickerProps): ReactNode {
  const { t } = useTranslation();
  const pickerId = useId();
  const [target, setTarget] = useState<number | null>(null);
  const chosen = options.find((item) => item.id === target) ?? options[0];
  if (chosen === undefined) {
    return null;
  }
  return (
    <div className={ui.row}>
      <label htmlFor={pickerId} className={ui.visuallyHidden}>
        {t('library.bulk.collection')}
      </label>
      <select
        id={pickerId}
        className={styles.select}
        value={chosen.id}
        onChange={(event) => {
          setTarget(Number(event.target.value));
        }}
      >
        {options.map((item) => (
          <option key={item.id} value={item.id}>
            {item.name}
          </option>
        ))}
      </select>
      <button
        type="button"
        className={ui.button}
        disabled={busy}
        onClick={() => {
          onAdd(chosen);
        }}
      >
        <Icon name="plus" size={16} />
        {t('library.bulk.addToCollection')}
      </button>
    </div>
  );
}

export function AddToCollection({
  publicationId,
  collectionHref,
}: AddToCollectionProps): ReactNode {
  const { t } = useTranslation();
  const member = usePublicationCollections(publicationId);
  const all = useAdminCollections('', 0, 100);
  const action = useCollectionAction();
  const [message, setMessage] = useState<string | null>(null);
  const memberIds = new Set((member.data ?? []).map((item) => item.id));
  const options = (all.data?.items ?? []).filter((item) => !memberIds.has(item.id));
  return (
    <div className={ui.stack}>
      <Memberships
        collections={member.data ?? []}
        collectionHref={collectionHref}
        busy={action.isPending}
        onRemove={(collection) => {
          action.mutate(
            { kind: 'remove', id: collection.id, publicationId },
            {
              onSuccess: () => {
                setMessage(t('collections.removed', { name: collection.name }));
              },
            },
          );
        }}
      />
      <CollectionPicker
        options={options}
        busy={action.isPending}
        onAdd={(collection) => {
          action.mutate(
            { kind: 'add', id: collection.id, publicationIds: [publicationId] },
            {
              onSuccess: () => {
                setMessage(t('collections.addedTo', { name: collection.name }));
              },
            },
          );
        }}
      />
      {all.data?.total === 0 ? <p className={ui.hint}>{t('library.bulk.noCollections')}</p> : null}
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <Status message={message} />
    </div>
  );
}
