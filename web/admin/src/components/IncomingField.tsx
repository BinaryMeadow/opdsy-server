import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibraryRequest } from '../api/types';
import styles from '../styles/ui.module.css';
import { Field } from './Field';

interface Props {
  draft: LibraryRequest;
  onChange: (draft: LibraryRequest) => void;
  disabled?: boolean;
}

export function IncomingField({ draft, onChange, disabled = false }: Props): ReactNode {
  const { t } = useTranslation();
  return (
    <Field label={t('library.incoming')} hint={t('library.incomingHint')} info={t('info.incoming')}>
      {({ id, describedBy }) => (
        <input
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          disabled={disabled}
          spellCheck={false}
          value={draft.incoming ?? ''}
          onChange={(event) => {
            onChange({ ...draft, incoming: event.target.value === '' ? null : event.target.value });
          }}
        />
      )}
    </Field>
  );
}
