import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import { Field } from './Field';

const MINIMUM_PASSWORD_LENGTH = 12;

export interface PasswordDraft {
  password: string;
  confirm: string;
}

export function passwordProblem(draft: PasswordDraft): 'short' | 'mismatch' | null {
  if (draft.password.length < MINIMUM_PASSWORD_LENGTH) {
    return 'short';
  }
  return draft.password === draft.confirm ? null : 'mismatch';
}

interface NewPasswordProps {
  value: PasswordDraft;
  onChange: (value: PasswordDraft) => void;
  showErrors: boolean;
}

export function NewPassword({ value, onChange, showErrors }: NewPasswordProps): ReactNode {
  const { t } = useTranslation();
  const problem = showErrors ? passwordProblem(value) : null;
  return (
    <>
      <Field
        label={t('password.new')}
        hint={t('password.hint', { count: MINIMUM_PASSWORD_LENGTH })}
        error={
          problem === 'short'
            ? t('password.tooShort', { count: MINIMUM_PASSWORD_LENGTH })
            : undefined
        }
      >
        {({ id, describedBy, invalid }) => (
          <input
            id={id}
            className={styles.input}
            type="password"
            autoComplete="new-password"
            aria-describedby={describedBy}
            aria-invalid={invalid}
            required
            value={value.password}
            onChange={(event) => {
              onChange({ ...value, password: event.target.value });
            }}
          />
        )}
      </Field>
      <Field
        label={t('password.confirm')}
        error={problem === 'mismatch' ? t('password.mismatch') : undefined}
      >
        {({ id, describedBy, invalid }) => (
          <input
            id={id}
            className={styles.input}
            type="password"
            autoComplete="new-password"
            aria-describedby={describedBy}
            aria-invalid={invalid}
            required
            value={value.confirm}
            onChange={(event) => {
              onChange({ ...value, confirm: event.target.value });
            }}
          />
        )}
      </Field>
    </>
  );
}
