import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibraryRequest } from '../api/types';
import { NullableTextField } from './Field';

interface Props {
  draft: LibraryRequest;
  onChange: (draft: LibraryRequest) => void;
  disabled?: boolean;
}

export function IncomingField({ draft, onChange, disabled = false }: Props): ReactNode {
  const { t } = useTranslation();
  return (
    <NullableTextField
      label={t('library.incoming')}
      hint={t('library.incomingHint')}
      info={t('info.incoming')}
      disabled={disabled}
      value={draft.incoming}
      onChange={(incoming) => {
        onChange({ ...draft, incoming });
      }}
    />
  );
}
