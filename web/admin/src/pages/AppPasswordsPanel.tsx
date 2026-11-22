import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { AppPasswordSummary, CreatedAppPassword } from '../api/types';
import { useAppPasswords, useCreateAppPassword, useRevokeAppPassword } from '../api/users';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { CopyButton } from '../components/CopyButton';
import { Field } from '../components/Field';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { TableWrap } from '../components/TableWrap';
import { AppPasswordGuide } from './AppPasswordGuide';
import { Icon } from '../components/Icon';

function CreatedNotice({
  created,
  userName,
}: {
  created: CreatedAppPassword;
  userName: string;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.notice} role="status" data-testid="app-password-created">
      <div className={styles.stack}>
        <p>{t('appPasswords.createdOnce', { name: created.appPassword.name, userName })}</p>
        <div className={styles.row}>
          <code className={styles.code}>{created.password}</code>
          <CopyButton value={created.password} label={t('appPasswords.copy')} />
        </div>
      </div>
    </div>
  );
}

function AppPasswordRow({
  item,
  onRevoke,
}: {
  item: AppPasswordSummary;
  onRevoke: () => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <tr>
      <td>{item.name}</td>
      <td>{formatDateTime(item.createdAt)}</td>
      <td>
        {item.lastUsedAt === null ? t('appPasswords.neverUsed') : formatDateTime(item.lastUsedAt)}
      </td>
      <td>
        {item.revokedAt === null ? (
          <button
            type="button"
            className={styles.danger}
            aria-label={t('appPasswords.revokeNamed', { name: item.name })}
            onClick={onRevoke}
          >
            <Icon name="trash" size={18} />
            {t('appPasswords.revoke')}
          </button>
        ) : (
          <span className={styles.badgeWarning}>{t('appPasswords.revoked')}</span>
        )}
      </td>
    </tr>
  );
}

function CreateForm({ create }: { create: ReturnType<typeof useCreateAppPassword> }): ReactNode {
  const { t } = useTranslation();
  const [name, setName] = useState('');
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        if (name.trim() !== '') {
          create.mutate(name.trim(), {
            onSuccess: () => {
              setName('');
            },
          });
        }
      }}
    >
      <Field
        label={t('appPasswords.name')}
        hint={t('appPasswords.nameHint')}
        info={t('info.appPassword')}
      >
        {({ id, describedBy }) => (
          <div className={formStyles.inlineForm}>
            <input
              id={id}
              className={styles.input}
              aria-describedby={describedBy}
              value={name}
              onChange={(event) => {
                setName(event.target.value);
              }}
            />
            <button
              type="submit"
              className={styles.primary}
              disabled={create.isPending || name.trim() === ''}
            >
              <Icon name="plus" size={18} />
              {t('appPasswords.create')}
            </button>
          </div>
        )}
      </Field>
    </form>
  );
}

function AppPasswordTable({
  items,
  onRevoke,
}: {
  items: readonly AppPasswordSummary[];
  onRevoke: (item: AppPasswordSummary) => void;
}): ReactNode {
  const { t } = useTranslation();
  if (items.length === 0) {
    return <p className={styles.muted}>{t('appPasswords.none')}</p>;
  }
  return (
    <TableWrap label={t('appPasswords.title')}>
      <table className={styles.table}>
        <caption className={styles.visuallyHidden}>{t('appPasswords.title')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('appPasswords.name')}</th>
            <th scope="col">{t('appPasswords.createdAt')}</th>
            <th scope="col">{t('appPasswords.lastUsed')}</th>
            <th scope="col">{t('appPasswords.status')}</th>
          </tr>
        </thead>
        <tbody>
          {items.map((item) => (
            <AppPasswordRow
              key={item.id}
              item={item}
              onRevoke={() => {
                onRevoke(item);
              }}
            />
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}

export function AppPasswordsPanel({
  userId,
  userName,
}: {
  userId: number;
  userName: string;
}): ReactNode {
  const { t } = useTranslation();
  const list = useAppPasswords(userId);
  const create = useCreateAppPassword(userId);
  const revoke = useRevokeAppPassword(userId);
  const [target, setTarget] = useState<AppPasswordSummary | null>(null);
  return (
    <div className={styles.stack}>
      <AppPasswordGuide userName={userName} />
      {create.isSuccess ? <CreatedNotice created={create.data} userName={userName} /> : null}
      {create.isError ? <ErrorMessage error={create.error} /> : null}
      {revoke.isError ? <ErrorMessage error={revoke.error} /> : null}
      <CreateForm create={create} />
      <QueryState query={list}>
        {(items) => <AppPasswordTable items={items} onRevoke={setTarget} />}
      </QueryState>
      <ConfirmDialog
        open={target !== null}
        destructive
        busy={revoke.isPending}
        title={t('appPasswords.revokeTitle', { name: target?.name ?? '' })}
        message={t('appPasswords.revokeMessage')}
        confirmLabel={t('appPasswords.revoke')}
        onCancel={() => {
          setTarget(null);
        }}
        onConfirm={() => {
          if (target !== null) {
            revoke.mutate(target.id, {
              onSettled: () => {
                setTarget(null);
              },
            });
          }
        }}
      />
    </div>
  );
}
