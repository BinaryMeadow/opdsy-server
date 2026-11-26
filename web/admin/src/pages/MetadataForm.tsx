import type { UseMutationResult } from '@tanstack/react-query';
import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMetadataAction } from '../api/publications';
import type { MetadataAction } from '../api/publications';
import type { PublicationDetail } from '../api/types';
import { Field } from '../components/Field';
import { ErrorMessage, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import type { DraftField, MetadataDraft } from './metadataDraft';
import {
  draftFromPublication,
  draftProblem,
  extractedValue,
  overrideFromDraft,
  TEXT_FIELDS,
} from './metadataDraft';

interface FieldProps {
  field: DraftField;
  draft: MetadataDraft;
  extracted: string;
  error: string | undefined;
  onChange: (draft: MetadataDraft) => void;
}

function MetadataField({ field, draft, extracted, error, onChange }: FieldProps): ReactNode {
  const { t } = useTranslation();
  const source =
    extracted === '' ? t('metadata.noExtracted') : t('metadata.extracted', { value: extracted });
  const hint = field === 'rating' ? `${t('metadata.ratingHint')} ${source}` : source;
  return (
    <Field label={t(`metadata.fields.${field}`)} hint={hint} error={error}>
      {({ id, describedBy, invalid }) =>
        field === 'description' ? (
          <textarea
            id={id}
            className={styles.input}
            rows={5}
            aria-describedby={describedBy}
            value={draft[field]}
            onChange={(event) => {
              onChange({ ...draft, [field]: event.target.value });
            }}
          />
        ) : (
          <input
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            aria-invalid={invalid}
            inputMode={field === 'seriesPosition' || field === 'rating' ? 'decimal' : undefined}
            value={draft[field]}
            onChange={(event) => {
              onChange({ ...draft, [field]: event.target.value });
            }}
          />
        )
      }
    </Field>
  );
}

interface MetadataFieldsProps {
  publication: PublicationDetail;
  action: UseMutationResult<unknown, Error, MetadataAction>;
}

function MetadataFields({ publication, action }: MetadataFieldsProps): ReactNode {
  const { t } = useTranslation();
  const [draft, setDraft] = useState(() =>
    draftFromPublication(publication.metadata.extracted, publication.metadata.override),
  );
  const [submitted, setSubmitted] = useState(false);
  const problem = submitted ? draftProblem(draft) : null;
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    setSubmitted(true);
    if (draftProblem(draft) === null) {
      action.mutate({
        kind: 'save',
        override: overrideFromDraft(
          draft,
          publication.metadata.extracted,
          publication.metadata.override,
        ),
      });
    }
  };
  return (
    <form className={styles.stack} onSubmit={submit} noValidate data-testid="metadata-form">
      <p className={styles.muted}>{t('metadata.description')}</p>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <div className={formStyles.formGrid}>
        {[...TEXT_FIELDS, 'description' as const].map((field) => (
          <MetadataField
            key={field}
            field={field}
            draft={draft}
            extracted={extractedValue(publication.metadata.extracted, field)}
            error={problem === field ? t(`metadata.invalid.${field}`) : undefined}
            onChange={setDraft}
          />
        ))}
      </div>
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={action.isPending}>
          <Icon name="check" size={18} />
          {t('metadata.save')}
        </button>
        {publication.metadata.override === null ? null : (
          <button
            type="button"
            className={styles.button}
            disabled={action.isPending}
            onClick={() => {
              action.mutate({ kind: 'clear' });
            }}
          >
            {t('metadata.clear')}
          </button>
        )}
        <Status tone="success" message={action.isSuccess ? t('metadata.saved') : null} />
      </div>
    </form>
  );
}

export function MetadataForm({ publication }: { publication: PublicationDetail }): ReactNode {
  const action = useMetadataAction(publication.id);
  return (
    <MetadataFields
      key={JSON.stringify(publication.metadata.override)}
      publication={publication}
      action={action}
    />
  );
}
