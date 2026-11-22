import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { progressPath } from '../api/operations';
import type { Role, UserSummary } from '../api/types';
import {
  useDeleteUser,
  useRemovePassword,
  useSetPassword,
  useUpdateUser,
  useUsers,
} from '../api/users';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { AvatarPicker } from '../components/AvatarPicker';
import { DisplayNameField } from '../components/DisplayNameField';
import { Checkbox } from '../components/Field';
import { ErrorMessage, Loading, Status } from '../components/Feedback';
import type { PasswordDraft } from '../components/NewPassword';
import { NewPassword, passwordProblem } from '../components/NewPassword';
import { Card, Page } from '../components/Page';
import { RoleSelect } from '../components/RoleSelect';
import styles from '../styles/ui.module.css';
import { AppPasswordsPanel } from './AppPasswordsPanel';
import { UserLibraryAccessPanel } from './UserLibraryAccessPanel';
import { NotFoundPage } from './ErrorPage';
import formStyles from './forms.module.css';
import { Icon } from '../components/Icon';

function AccountForm({ user }: { user: UserSummary }): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateUser();
  const [role, setRole] = useState<Role>(user.role);
  const [disabled, setDisabled] = useState(user.isDisabled);
  const [displayName, setDisplayName] = useState(user.displayName ?? '');
  const [avatar, setAvatar] = useState(user.avatar ?? '');
  return (
    <form
      className={formStyles.narrowForm}
      onSubmit={(event) => {
        event.preventDefault();
        update.mutate({ id: user.id, role, disabled, displayName, avatar });
      }}
    >
      {update.isError ? <ErrorMessage error={update.error} /> : null}
      <DisplayNameField value={displayName} onChange={setDisplayName} />
      <AvatarPicker
        value={avatar}
        name={displayName.trim() || user.userName}
        onChange={setAvatar}
      />
      <RoleSelect value={role} onChange={setRole} />
      <Checkbox
        label={t('users.disable')}
        hint={t('users.disableHint')}
        checked={disabled}
        onChange={setDisabled}
      />
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={update.isPending}>
          <Icon name="check" size={18} />
          {t('common.save')}
        </button>
        <Status tone="success" message={update.isSuccess ? t('common.saved') : null} />
      </div>
    </form>
  );
}

function PasswordForm({ user }: { user: UserSummary }): ReactNode {
  const { t } = useTranslation();
  const setPassword = useSetPassword();
  const [draft, setDraft] = useState<PasswordDraft>({ password: '', confirm: '' });
  const [submitted, setSubmitted] = useState(false);
  return (
    <form
      className={formStyles.narrowForm}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        setSubmitted(true);
        if (passwordProblem(draft) === null) {
          setPassword.mutate(
            { id: user.id, password: draft.password },
            {
              onSuccess: () => {
                setDraft({ password: '', confirm: '' });
                setSubmitted(false);
              },
            },
          );
        }
      }}
    >
      {setPassword.isError ? <ErrorMessage error={setPassword.error} /> : null}
      <NewPassword value={draft} onChange={setDraft} showErrors={submitted} />
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={setPassword.isPending}>
          <Icon name="key" size={18} />
          {t('users.setPassword')}
        </button>
        <Status
          tone="success"
          message={setPassword.isSuccess ? t('users.passwordChanged') : null}
        />
      </div>
    </form>
  );
}

function RemovePassword({ user }: { user: UserSummary }): ReactNode {
  const { t } = useTranslation();
  const remove = useRemovePassword();
  if (user.role !== 'reader') {
    return null;
  }
  if (user.hasPassword === false) {
    return <p className={styles.muted}>{t('users.passwordlessNote')}</p>;
  }
  return (
    <div className={styles.stack}>
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <p className={styles.muted}>{t('users.removePasswordHint')}</p>
      <div>
        <button
          type="button"
          className={styles.button}
          disabled={remove.isPending}
          onClick={() => {
            remove.mutate(user.id);
          }}
        >
          <Icon name="lock" size={18} />
          {t('users.removePassword')}
        </button>
      </div>
    </div>
  );
}

function DeleteUser({ user }: { user: UserSummary }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const remove = useDeleteUser();
  const [open, setOpen] = useState(false);
  return (
    <>
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <p className={styles.muted}>{t('users.deleteDescription')}</p>
      <div>
        <button
          type="button"
          className={styles.danger}
          onClick={() => {
            setOpen(true);
          }}
        >
          <Icon name="trash" size={18} />
          {t('users.delete')}
        </button>
      </div>
      <ConfirmDialog
        open={open}
        destructive
        busy={remove.isPending}
        title={t('users.deleteTitle', { name: user.userName })}
        message={t('users.deleteMessage')}
        confirmLabel={t('users.delete')}
        onCancel={() => {
          setOpen(false);
        }}
        onConfirm={() => {
          remove.mutate(user.id, {
            onSuccess: () => {
              setOpen(false);
              void navigate('/users', { replace: true });
            },
            onError: () => {
              setOpen(false);
            },
          });
        }}
      />
    </>
  );
}

export function UserPage(): ReactNode {
  const { t } = useTranslation();
  const params = useParams();
  const users = useUsers();
  if (users.isPending) {
    return <Loading />;
  }
  if (users.isError) {
    return <ErrorMessage error={users.error} />;
  }
  const user = users.data.find((item) => String(item.id) === params.id);
  if (user === undefined) {
    return <NotFoundPage />;
  }
  return (
    <Page icon="user" title={user.userName} description={t(`users.roles.${user.role}`)}>
      <Card title={t('users.account')} icon="user">
        <AccountForm key={`${user.role}-${String(user.isDisabled)}`} user={user} />
      </Card>
      <Card title={t('userAccess.title')} icon="library">
        <UserLibraryAccessPanel userId={user.id} />
      </Card>
      <Card title={t('users.password')} icon="key">
        <div className={styles.stack}>
          <RemovePassword user={user} />
          <PasswordForm user={user} />
        </div>
      </Card>
      <Card title={t('appPasswords.title')} icon="lock">
        <AppPasswordsPanel userId={user.id} userName={user.userName} />
      </Card>
      <Card title={t('users.progress')} icon="bookmark">
        <div className={styles.stack}>
          <p className={styles.muted}>{t('users.progressDescription')}</p>
          <div className={styles.row}>
            <a
              className={styles.button}
              href={progressPath(user.id)}
              download
              data-testid="progress-link"
            >
              <Icon name="download" size={18} />
              {t('users.progressDownload')}
            </a>
          </div>
        </div>
      </Card>
      <Card title={t('library.dangerZone')} icon="warning">
        <DeleteUser user={user} />
      </Card>
    </Page>
  );
}
