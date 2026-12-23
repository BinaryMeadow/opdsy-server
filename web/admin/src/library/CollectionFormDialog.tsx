import type { FormEvent, ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import type { CollectionAction } from './collectionsApi';
import { COLLECTION_LIMITS, useCollectionAction } from './collectionsApi';
import { cx } from '../components/format';
import dialogStyles from '../components/ConfirmDialog.module.css';
import { ErrorMessage } from '../components/Feedback';
import { CollectionDialog } from './CollectionDialog';
import ui from '../styles/ui.module.css';
import styles from './collections.module.css';
import type { WebCollectionSummary } from './types';

export interface EditableCollection {
  id: number;
  name: string;
  description: string | null;
  showOnHome: boolean;
}

function Counter({ id, value, limit }: { id: string; value: string; limit: number }): ReactNode {
  const { t } = useTranslation();
  return (
    <span id={id} className={styles.counter} aria-live="polite">
      {t('library.collectionForm.counter', { count: value.length, limit })}
    </span>
  );
}

function NameField({
  id,
  value,
  error,
  onChange,
}: {
  id: string;
  value: string;
  error: string | null;
  onChange: (value: string) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={ui.field}>
      <div className={styles.labelRow}>
        <label className={ui.label} htmlFor={`${id}-name`}>
          {t('library.collectionForm.name')}
        </label>
        <Counter id={`${id}-name-count`} value={value} limit={COLLECTION_LIMITS.name} />
      </div>
      <input
        id={`${id}-name`}
        className={ui.input}
        value={value}
        maxLength={COLLECTION_LIMITS.name}
        placeholder={t('library.picker.namePlaceholder')}
        aria-invalid={error !== null}
        aria-describedby={error === null ? `${id}-name-count` : `${id}-name-count ${id}-name-error`}
        onChange={(event) => {
          onChange(event.target.value);
        }}
      />
      {error === null ? null : (
        <span id={`${id}-name-error`} className={ui.errorText}>
          {error}
        </span>
      )}
    </div>
  );
}

function DescriptionField({
  id,
  value,
  onChange,
}: {
  id: string;
  value: string;
  onChange: (value: string) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={ui.field}>
      <div className={styles.labelRow}>
        <label className={ui.label} htmlFor={`${id}-description`}>
          {t('library.collectionForm.description')}
        </label>
        <Counter
          id={`${id}-description-count`}
          value={value}
          limit={COLLECTION_LIMITS.description}
        />
      </div>
      <textarea
        id={`${id}-description`}
        className={ui.input}
        value={value}
        maxLength={COLLECTION_LIMITS.description}
        rows={3}
        placeholder={t('library.collectionForm.descriptionPlaceholder')}
        aria-describedby={`${id}-description-count`}
        onChange={(event) => {
          onChange(event.target.value);
        }}
      />
    </div>
  );
}

function HomeField({
  id,
  checked,
  onChange,
}: {
  id: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <label className={ui.checkbox}>
      <input
        type="checkbox"
        checked={checked}
        aria-describedby={`${id}-home-hint`}
        onChange={(event) => {
          onChange(event.target.checked);
        }}
      />
      <span>
        {t('library.collectionForm.showOnHome')}
        <span id={`${id}-home-hint`} className={cx(ui.hint, styles.block)}>
          {t('library.collectionForm.showOnHomeHint')}
        </span>
      </span>
    </label>
  );
}

interface Draft {
  name: string;
  description: string;
  showOnHome: boolean;
}

function draftOf(collection: EditableCollection | null): Draft {
  return {
    name: collection?.name ?? '',
    description: collection?.description ?? '',
    showOnHome: collection?.showOnHome ?? false,
  };
}

function saveAction(collection: EditableCollection | null, draft: Draft): CollectionAction {
  const description = draft.description.trim();
  const fields = {
    name: draft.name.trim(),
    description: description === '' ? null : description,
    showOnHome: draft.showOnHome,
  };
  return collection === null
    ? { kind: 'create', fields }
    : { kind: 'update', id: collection.id, fields };
}

function FormBody({
  collection,
  titleId,
  onClose,
  onSaved,
}: {
  collection: EditableCollection | null;
  titleId: string;
  onClose: () => void;
  onSaved: ((summary: WebCollectionSummary) => void) | undefined;
}): ReactNode {
  const { t } = useTranslation();
  const id = useId();
  const action = useCollectionAction();
  const [draft, setDraft] = useState(() => draftOf(collection));
  const creating = collection === null;
  const [nameError, setNameError] = useState<string | null>(null);
  const duplicate = action.error instanceof ApiError && action.error.status === 409;
  const visibleNameError = nameError ?? (duplicate ? t('library.collectionForm.duplicate') : null);
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    if (draft.name.trim() === '') {
      setNameError(t('library.collectionForm.nameRequired'));
      return;
    }
    action.mutate(saveAction(collection, draft), {
      onSuccess: (saved) => {
        onSaved?.(saved as WebCollectionSummary);
        onClose();
      },
    });
  };
  return (
    <form className={ui.stack} onSubmit={submit} noValidate>
      <h2 id={titleId}>
        {t(creating ? 'library.collectionForm.createTitle' : 'library.collectionForm.editTitle')}
      </h2>
      <NameField
        id={id}
        value={draft.name}
        error={visibleNameError}
        onChange={(name) => {
          setDraft({ ...draft, name });
          setNameError(null);
          action.reset();
        }}
      />
      <DescriptionField
        id={id}
        value={draft.description}
        onChange={(description) => {
          setDraft({ ...draft, description });
        }}
      />
      <HomeField
        id={id}
        checked={draft.showOnHome}
        onChange={(showOnHome) => {
          setDraft({ ...draft, showOnHome });
        }}
      />
      {action.isError && !duplicate ? <ErrorMessage error={action.error} /> : null}
      <div className={dialogStyles.actions}>
        <button type="button" className={ui.button} onClick={onClose}>
          {t('common.cancel')}
        </button>
        <button type="submit" className={ui.primary} disabled={action.isPending}>
          {t(creating ? 'library.collectionForm.create' : 'common.save')}
        </button>
      </div>
    </form>
  );
}

/** Creates a collection, or edits one when given. */
export function CollectionFormDialog({
  open,
  collection = null,
  onClose,
  onSaved,
}: {
  open: boolean;
  collection?: EditableCollection | null;
  onClose: () => void;
  onSaved?: (summary: WebCollectionSummary) => void;
}): ReactNode {
  return (
    <CollectionDialog open={open} onClose={onClose}>
      {(titleId) => (
        <FormBody collection={collection} titleId={titleId} onClose={onClose} onSaved={onSaved} />
      )}
    </CollectionDialog>
  );
}

export function editable(collection: EditableCollection): EditableCollection {
  return {
    id: collection.id,
    name: collection.name,
    description: collection.description,
    showOnHome: collection.showOnHome,
  };
}
