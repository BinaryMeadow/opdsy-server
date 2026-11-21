import type { UseMutationResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibraryAccess } from '../api/types';
import { useLibraryAccess, useSaveLibraryAccess, useUsers } from '../api/users';
import styles from '../styles/ui.module.css';
import { Checkbox } from './Field';
import { ErrorMessage, QueryState, Status } from './Feedback';
import { Icon } from './Icon';

function AccessForm({
  initial,
  save,
}: {
  initial: LibraryAccess;
  save: UseMutationResult<unknown, Error, LibraryAccess>;
}): ReactNode {
  const { t } = useTranslation();
  const users = useUsers();
  const [draft, setDraft] = useState(initial);
  return (
    <form
      className={styles.stack}
      onSubmit={(event) => {
        event.preventDefault();
        save.mutate(draft);
      }}
    >
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <Checkbox
        label={t('access.allowAnonymous')}
        hint={t('access.allowAnonymousHint')}
        checked={draft.allowAnonymous}
        onChange={(allowAnonymous) => {
          setDraft({ ...draft, allowAnonymous });
        }}
      />
      <Checkbox
        label={t('access.restricted')}
        hint={t('access.restrictedHint')}
        checked={draft.restricted}
        onChange={(restricted) => {
          setDraft({ ...draft, restricted });
        }}
      />
      {draft.restricted ? (
        <fieldset className={styles.card}>
          <legend className={styles.label}>{t('access.users')}</legend>
          <QueryState query={users}>
            {(items) => (
              <div className={styles.stack}>
                {items
                  .filter((user) => user.role !== 'admin')
                  .map((user) => (
                    <Checkbox
                      key={user.id}
                      label={user.userName}
                      checked={draft.userIds.includes(user.id)}
                      onChange={(checked) => {
                        setDraft({
                          ...draft,
                          userIds: checked
                            ? [...draft.userIds, user.id]
                            : draft.userIds.filter((id) => id !== user.id),
                        });
                      }}
                    />
                  ))}
                <p className={styles.hint}>{t('access.adminsAlways')}</p>
              </div>
            )}
          </QueryState>
        </fieldset>
      ) : null}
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

export function AccessEditor({ libraryId }: { libraryId: number }): ReactNode {
  const access = useLibraryAccess(libraryId);
  const save = useSaveLibraryAccess(libraryId);
  return (
    <QueryState query={access}>
      {(data) => <AccessForm key={JSON.stringify(data)} initial={data} save={save} />}
    </QueryState>
  );
}
