import type { FormEvent, ReactNode } from 'react';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionAction } from './collectionsApi';
import { COLLECTION_LIMITS } from './collectionsApi';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './collectionPicker.module.css';
import type { WebCollectionSummary } from './types';

export interface Feedback {
  message: string;
  undo: CollectionAction | null;
}

export function CollectionRow({
  collection,
  checked,
  busy,
  onToggle,
}: {
  collection: WebCollectionSummary;
  checked: boolean;
  busy: boolean;
  onToggle: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const cover = collection.covers?.[0] ?? collection.cover;
  return (
    <li>
      <label className={styles.option}>
        <input type="checkbox" checked={checked} disabled={busy} onChange={onToggle} />
        <span className={styles.thumb} aria-hidden="true">
          {cover === null ? <Icon name="collection" size={16} /> : <img src={cover} alt="" />}
        </span>
        <span className={styles.text}>
          <span className={styles.name}>{collection.name}</span>
          <span className={styles.meta}>
            {collection.count === 0
              ? t('library.picker.empty')
              : t('library.picker.books', { count: collection.count })}
            {collection.showOnHome ? ` · ${t('library.picker.onHome')}` : ''}
          </span>
        </span>
      </label>
    </li>
  );
}

export function FavouriteRow({
  checked,
  busy,
  onToggle,
}: {
  checked: boolean;
  busy: boolean;
  onToggle: () => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <li>
      <label className={styles.option}>
        <input type="checkbox" checked={checked} disabled={busy} onChange={onToggle} />
        <span className={styles.thumb} aria-hidden="true">
          <Icon name="heart" size={16} />
        </span>
        <span className={styles.text}>
          <span className={styles.name}>{t('library.picker.favourites')}</span>
          <span className={styles.meta}>{t('library.picker.favouritesHint')}</span>
        </span>
      </label>
    </li>
  );
}

function NewCollectionForm({
  busy,
  onCreate,
  onDone,
}: {
  busy: boolean;
  onCreate: (name: string, done: () => void) => void;
  onDone: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const id = useId();
  const input = useRef<HTMLInputElement>(null);
  const [name, setName] = useState('');
  const [invalid, setInvalid] = useState(false);
  useEffect(() => {
    // The user has just asked for this field, so moving focus to it is expected.
    input.current?.focus();
  }, []);
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    const trimmed = name.trim();
    if (trimmed === '') {
      setInvalid(true);
      return;
    }
    onCreate(trimmed, onDone);
  };
  return (
    <form className={styles.newForm} onSubmit={submit} noValidate>
      <label className={ui.label} htmlFor={id}>
        {t('library.picker.newName')}
      </label>
      <div className={styles.newFields}>
        <input
          ref={input}
          id={id}
          className={ui.input}
          value={name}
          maxLength={COLLECTION_LIMITS.name}
          aria-invalid={invalid}
          aria-describedby={invalid ? `${id}-error` : undefined}
          placeholder={t('library.picker.namePlaceholder')}
          onChange={(event) => {
            setName(event.target.value);
            setInvalid(false);
          }}
        />
        <button type="submit" className={ui.primary} disabled={busy}>
          {t('library.picker.createAdd')}
        </button>
      </div>
      {invalid ? (
        <span id={`${id}-error`} className={ui.errorText}>
          {t('library.collectionForm.nameRequired')}
        </span>
      ) : null}
    </form>
  );
}

export function NewCollection({
  busy,
  onCreate,
}: {
  busy: boolean;
  onCreate: (name: string, done: () => void) => void;
}): ReactNode {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  if (open) {
    return (
      <NewCollectionForm
        busy={busy}
        onCreate={onCreate}
        onDone={() => {
          setOpen(false);
        }}
      />
    );
  }
  return (
    <button
      type="button"
      className={styles.newRow}
      onClick={() => {
        setOpen(true);
      }}
    >
      <Icon name="plus" size={18} />
      {t('library.picker.new')}
    </button>
  );
}

export function PickerFooter({
  feedback,
  busy,
  onUndo,
  onClose,
}: {
  feedback: Feedback | null;
  busy: boolean;
  onUndo: (change: CollectionAction) => void;
  onClose: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const undo = feedback?.undo ?? null;
  return (
    <div className={styles.foot}>
      <p role="status" className={styles.status}>
        {feedback === null ? t('library.picker.autosave') : feedback.message}
        {undo === null ? null : (
          <button
            type="button"
            className={styles.undo}
            disabled={busy}
            onClick={() => {
              onUndo(undo);
            }}
          >
            {t('library.picker.undo')}
          </button>
        )}
      </p>
      <button type="button" className={ui.primary} onClick={onClose}>
        {t('library.picker.done')}
      </button>
    </div>
  );
}
