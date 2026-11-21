import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import { Field } from './Field';

interface DisplayNameFieldProps {
  value: string;
  onChange: (value: string) => void;
}

export function DisplayNameField({ value, onChange }: DisplayNameFieldProps): ReactNode {
  const { t } = useTranslation();
  return (
    <Field label={t('users.displayName')} hint={t('users.displayNameHint')}>
      {({ id, describedBy }) => (
        <input
          id={id}
          className={styles.input}
          autoComplete="name"
          aria-describedby={describedBy}
          maxLength={64}
          value={value}
          onChange={(event) => {
            onChange(event.target.value);
          }}
        />
      )}
    </Field>
  );
}
