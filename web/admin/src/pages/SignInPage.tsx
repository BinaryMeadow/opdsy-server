import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, useSearchParams } from 'react-router';
import { ApiError } from '../api/client';
import { isAdmin, useSession, useSignIn } from '../api/session';
import { Loading } from '../components/Feedback';
import { Field } from '../components/Field';
import { Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';

function safeNext(value: string | null): string {
  return value !== null && value.startsWith('/') && !value.startsWith('//') ? value : '/';
}

function signInError(error: unknown, t: (key: string) => string): string {
  if (error instanceof ApiError && error.status === 429) {
    return t('signIn.throttled');
  }
  if (error instanceof ApiError && (error.status === 401 || error.status === 400)) {
    return t('signIn.refused');
  }
  return t('errors.generic');
}

export function SignInPage(): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const signIn = useSignIn();
  const [params] = useSearchParams();
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  if (session.isPending) {
    return <Loading />;
  }
  if (session.data?.setupRequired === true) {
    return <Navigate to="/setup" replace />;
  }
  if (isAdmin(session.data)) {
    return <Navigate to={safeNext(params.get('next'))} replace />;
  }
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    signIn.mutate({ userName: userName.trim(), password });
  };
  return (
    <Page title={t('signIn.title')} description={t('signIn.description')}>
      <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
        {signIn.isError ? (
          <div className={styles.error} role="alert">
            {signInError(signIn.error, t)}
          </div>
        ) : null}
        <Field label={t('signIn.userName')}>
          {({ id, describedBy }) => (
            <input
              id={id}
              className={styles.input}
              aria-describedby={describedBy}
              autoComplete="username"
              required
              value={userName}
              onChange={(event) => {
                setUserName(event.target.value);
              }}
            />
          )}
        </Field>
        <Field label={t('signIn.password')}>
          {({ id, describedBy }) => (
            <input
              id={id}
              className={styles.input}
              type="password"
              aria-describedby={describedBy}
              autoComplete="current-password"
              required
              value={password}
              onChange={(event) => {
                setPassword(event.target.value);
              }}
            />
          )}
        </Field>
        <div>
          <button
            type="submit"
            className={styles.primary}
            disabled={signIn.isPending || userName.trim() === '' || password === ''}
          >
            {signIn.isPending ? t('signIn.signingIn') : t('signIn.submit')}
          </button>
        </div>
      </form>
    </Page>
  );
}
