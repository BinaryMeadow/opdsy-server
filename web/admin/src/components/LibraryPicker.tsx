import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibrarySummary } from '../api/types';
import styles from '../styles/ui.module.css';
import { Field } from './Field';

interface LibraryPickerProps {
  libraries: readonly LibrarySummary[];
  value: number | null;
  onChange: (id: number | null) => void;
  allowAll?: boolean;
}

export function LibraryPicker({
  libraries,
  value,
  onChange,
  allowAll = false,
}: LibraryPickerProps): ReactNode {
  const { t } = useTranslation();
  return (
    <Field label={t('library.pick')}>
      {({ id, describedBy }) => (
        <select
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          value={value === null ? '' : String(value)}
          onChange={(event) => {
            onChange(event.target.value === '' ? null : Number(event.target.value));
          }}
        >
          {allowAll ? <option value="">{t('library.allLibraries')}</option> : null}
          {libraries.map((library) => (
            <option key={library.id} value={String(library.id)}>
              {library.name}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}
