import { Avatar } from '../components/Avatar';
import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Paged } from '../components/Pager';
import { Link } from 'react-router';
import type { Role } from '../api/types';
import { useCreateUser, useUsers } from '../api/users';
import { Checkbox, Field } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import type { PasswordDraft } from '../components/NewPassword';
import { NewPassword, passwordProblem } from '../components/NewPassword';
import { Card, Page } from '../components/Page';
import { RoleSelect } from '../components/RoleSelect';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { TableWrap } from '../components/TableWrap';
import { Icon } from '../components/Icon';

function CreateUser(): ReactNode {
  const { t } = useTranslation();
  const create = useCreateUser();
  const [userName, setUserName] = useState('');
  const [role, setRole] = useState<Role>('reader');
  const [password, setPassword] = useState<PasswordDraft>({ password: '', confirm: '' });
  const [noPassword, setNoPassword] = useState(false);
  const [submitted, setSubmitted] = useState(false);
  const passwordless = noPassword && role === 'reader';
  const nameProblem = userName.trim() === '' ? t('users.userNameRequired') : undefined;
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    setSubmitted(true);
    if (nameProblem !== undefined || (!passwordless && passwordProblem(password) !== null)) {
      return;
    }
    create.mutate(
      { userName: userName.trim(), password: passwordless ? '' : password.password, role },
      {
        onSuccess: () => {
          setUserName('');
          setPassword({ password: '', confirm: '' });
          setRole('reader');
          setNoPassword(false);
          setSubmitted(false);
        },
      },
    );
  };
  return (
    <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
      {create.isError ? <ErrorMessage error={create.error} /> : null}
      <Field label={t('users.userName')} error={submitted ? nameProblem : undefined}>
        {({ id, describedBy, invalid }) => (
          <input
            id={id}
            className={styles.input}
            autoComplete="off"
            aria-describedby={describedBy}
            aria-invalid={invalid}
            value={userName}
            onChange={(event) => {
              setUserName(event.target.value);
            }}
          />
        )}
      </Field>
      <RoleSelect value={role} onChange={setRole} />
      {role === 'reader' ? (
        <Checkbox
          label={t('users.noPassword')}
          hint={t('users.noPasswordHint')}
          checked={noPassword}
          onChange={setNoPassword}
        />
      ) : null}
      {passwordless ? null : (
        <NewPassword value={password} onChange={setPassword} showErrors={submitted} />
      )}
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={create.isPending}>
          <Icon name="user-plus" size={18} />
          {t('users.create')}
        </button>
        <Status tone="success" message={create.isSuccess ? t('users.created') : null} />
      </div>
    </form>
  );
}

export function UsersPage(): ReactNode {
  const { t } = useTranslation();
  const users = useUsers();
  return (
    <Page icon="users" title={t('users.title')} description={t('users.description')}>
      <Card title={t('users.list')} icon="users">
        <QueryState query={users}>
          {(items) => (
            <Paged items={items} take={20}>
              {(visible) => (
                <TableWrap label={t('users.list')}>
                  <table className={styles.table}>
                    <caption className={styles.visuallyHidden}>{t('users.list')}</caption>
                    <thead>
                      <tr>
                        <th scope="col">{t('users.userName')}</th>
                        <th scope="col">{t('users.role')}</th>
                        <th scope="col">{t('users.status')}</th>
                        <th scope="col">{t('users.createdAt')}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {visible.map((user) => (
                        <tr key={user.id}>
                          <td>
                            <span className={styles.withAvatar}>
                              <Avatar
                                avatar={user.avatar}
                                name={user.displayName ?? user.userName}
                                className={styles.avatarSmall}
                              />
                              <Link to={`/users/${String(user.id)}`}>{user.userName}</Link>
                            </span>
                          </td>
                          <td>
                            {t(`users.roles.${user.role}`)}
                            {user.limitedLibraryAccess ? (
                              <>
                                {' '}
                                <span className={styles.badge}>{t('userAccess.limitedBadge')}</span>
                              </>
                            ) : null}
                          </td>
                          <td>
                            <span
                              className={
                                user.isDisabled ? styles.badgeWarning : styles.badgeSuccess
                              }
                            >
                              {user.isDisabled ? t('users.disabled') : t('users.active')}
                            </span>
                            {user.hasPassword === false ? (
                              <>
                                {' '}
                                <span className={styles.badge}>{t('users.passwordless')}</span>
                              </>
                            ) : null}
                          </td>
                          <td>{formatDateTime(user.createdAt)}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </TableWrap>
              )}
            </Paged>
          )}
        </QueryState>
      </Card>
      <Card title={t('users.add')} icon="user-plus">
        <CreateUser />
      </Card>
    </Page>
  );
}
