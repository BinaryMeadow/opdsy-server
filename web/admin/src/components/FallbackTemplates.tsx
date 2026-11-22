import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibraryRequest } from '../api/types';
import styles from '../styles/ui.module.css';
import local from './LibraryFields.module.css';
import { Field } from './Field';
import { Icon } from './Icon';

const MAX_FALLBACKS = 10;

const PLACEHOLDER = '{author}/{title}';

interface Props {
  draft: LibraryRequest;
  onChange: (draft: LibraryRequest) => void;
  disabled?: boolean;
}

export function FallbackTemplates({ draft, onChange, disabled = false }: Props): ReactNode {
  const { t } = useTranslation();
  const fallbacks = draft.fallbackTemplates;
  const update = (next: string[]): void => {
    onChange({ ...draft, fallbackTemplates: next });
  };
  return (
    <fieldset className={styles.fieldset}>
      <legend className={styles.label}>{t('organisation.fallbacks.title')}</legend>
      <p className={styles.hint}>{t('organisation.fallbacks.hint')}</p>
      {fallbacks.map((value, index) => (
        <div key={index} className={local.fallbackRow}>
          <Field label={t('organisation.fallbacks.label', { number: index + 1 })}>
            {({ id, describedBy }) => (
              <input
                id={id}
                className={styles.input}
                aria-describedby={describedBy}
                disabled={disabled}
                spellCheck={false}
                placeholder={PLACEHOLDER}
                value={value}
                onChange={(event) => {
                  update(fallbacks.map((item, i) => (i === index ? event.target.value : item)));
                }}
              />
            )}
          </Field>
          <button
            type="button"
            className={styles.button}
            disabled={disabled}
            aria-label={t('organisation.fallbacks.remove', { number: index + 1 })}
            onClick={() => {
              update(fallbacks.filter((_item, i) => i !== index));
            }}
          >
            <Icon name="trash" size={18} />
          </button>
        </div>
      ))}
      <div>
        <button
          type="button"
          className={styles.button}
          disabled={disabled || fallbacks.length >= MAX_FALLBACKS}
          onClick={() => {
            update([...fallbacks, '']);
          }}
        >
          <Icon name="plus" size={18} />
          {t('organisation.fallbacks.add')}
        </button>
      </div>
    </fieldset>
  );
}
