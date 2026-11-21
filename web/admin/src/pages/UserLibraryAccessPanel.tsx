import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserLibraryAccess, UserLibraryAccessItem } from '../api/types';
import { useSaveUserLibraryAccess, useUserLibraryAccess } from '../api/users';
import { Checkbox } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';
import local from './UserLibraryAccessPanel.module.css';

const MODES = ['all', 'limited'] as const;

function isOpen(library: UserLibraryAccessItem): boolean {
  return !library.restricted || library.allowAnonymous;
}

function AccessForm({ initial }: { initial: UserLibraryAccess }): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const save = useSaveUserLibraryAccess(initial.userId);
  const [limited, setLimited] = useState(initial.limited);
  const [granted, setGranted] = useState<number[]>(
    initial.libraries.filter((library) => library.granted).map((library) => library.libraryId),
  );
  if (initial.isAdmin) {
    return <p className={styles.muted}>{t('userAccess.admin')}</p>;
  }
  return (
    <form
      className={styles.stack}
      onSubmit={(event) => {
        event.preventDefault();
        save.mutate({ limited, libraryIds: granted });
      }}
    >
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <fieldset className={local.modes}>
        <legend className={styles.label}>{t('userAccess.mode')}</legend>
        {MODES.map((mode) => (
          <label key={mode} className={local.mode}>
            <input
              type="radio"
              name={name}
              value={mode}
              checked={limited === (mode === 'limited')}
              onChange={() => {
                setLimited(mode === 'limited');
              }}
            />
            <span className={styles.label}>{t(`userAccess.modes.${mode}.title`)}</span>
            <span className={styles.hint}>{t(`userAccess.modes.${mode}.description`)}</span>
          </label>
        ))}
      </fieldset>
      <fieldset className={local.libraries}>
        <legend className={styles.label}>{t('userAccess.libraries')}</legend>
        {initial.libraries.length === 0 ? (
          <p className={styles.muted}>{t('userAccess.noLibraries')}</p>
        ) : (
          initial.libraries.map((library) => {
            const alwaysOn = !limited && isOpen(library);
            return (
              <Checkbox
                key={library.libraryId}
                label={library.name}
                {...(alwaysOn ? { hint: t('userAccess.openToAll') } : {})}
                checked={alwaysOn || granted.includes(library.libraryId)}
                disabled={alwaysOn}
                onChange={(checked) => {
                  setGranted(
                    checked
                      ? [...granted, library.libraryId]
                      : granted.filter((id) => id !== library.libraryId),
                  );
                }}
              />
            );
          })
        )}
      </fieldset>
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={save.isPending}>
          <Icon name="check" size={18} />
          {t('access.save')}
        </button>
        <Status message={save.isSuccess ? t('common.saved') : null} />
      </div>
    </form>
  );
}

export function UserLibraryAccessPanel({ userId }: { userId: number }): ReactNode {
  const access = useUserLibraryAccess(userId);
  return (
    <QueryState query={access}>
      {(data) => <AccessForm key={JSON.stringify(data)} initial={data} />}
    </QueryState>
  );
}
