import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { Role } from '../api/types';
import styles from '../styles/ui.module.css';
import { Field } from './Field';

const ROLES: readonly Role[] = ['reader', 'admin'];

export function RoleSelect({
  value,
  onChange,
}: {
  value: Role;
  onChange: (role: Role) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <Field label={t('users.role')} hint={t('users.roleHint')} info={t('info.role')}>
      {({ id, describedBy }) => (
        <select
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          value={value}
          onChange={(event) => {
            onChange(event.target.value === 'admin' ? 'admin' : 'reader');
          }}
        >
          {ROLES.map((role) => (
            <option key={role} value={role}>
              {t(`users.roles.${role}`)}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}
