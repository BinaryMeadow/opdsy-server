import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionRequest } from '../api/collections';
import { ErrorMessage, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';

interface CollectionFormProps {
  initial?: CollectionRequest;
  busy: boolean;
  error: Error | null;
  submitLabel: string;
  status: string | null;
  onSubmit: (request: CollectionRequest) => void;
}

export function CollectionForm({
  initial,
  busy,
  error,
  submitLabel,
  status,
  onSubmit,
}: CollectionFormProps): ReactNode {
  const { t } = useTranslation();
  const [name, setName] = useState(initial?.name ?? '');
  const [description, setDescription] = useState(initial?.description ?? '');
  const [submitted, setSubmitted] = useState(false);
  const problem = name.trim() === '' ? t('collections.nameRequired') : undefined;
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    setSubmitted(true);
    if (problem !== undefined) {
      return;
    }
    const trimmed = description.trim();
    onSubmit({ name: name.trim(), description: trimmed === '' ? null : trimmed });
  };
  return (
    <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
      {error === null ? null : <ErrorMessage error={error} />}
      <Field label={t('collections.name')} error={submitted ? problem : undefined}>
        {({ id, describedBy, invalid }) => (
          <input
            id={id}
            className={styles.input}
            maxLength={200}
            aria-describedby={describedBy}
            aria-invalid={invalid}
            value={name}
            onChange={(event) => {
              setName(event.target.value);
            }}
          />
        )}
      </Field>
      <Field label={t('collections.descriptionLabel')}>
        {({ id, describedBy }) => (
          <textarea
            id={id}
            className={styles.input}
            rows={3}
            maxLength={2000}
            aria-describedby={describedBy}
            value={description}
            onChange={(event) => {
              setDescription(event.target.value);
            }}
          />
        )}
      </Field>
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={busy}>
          <Icon name="check" size={18} />
          {submitLabel}
        </button>
        <Status tone="success" message={status} />
      </div>
    </form>
  );
}
