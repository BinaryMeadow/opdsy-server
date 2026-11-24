import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, useSearchParams } from 'react-router';
import { ApiError } from '../api/client';
import { isAdmin, useSession, useSignIn } from '../api/session';
import type { Session } from '../api/types';
import { ExternalRedirect } from '../components/ExternalRedirect';
import { Loading } from '../components/Feedback';
import { Checkbox, Field } from '../components/Field';
import { AuthPage } from '../components/AuthPage';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';

function safeNext(value: string | null): string {
  return value !== null && value.startsWith('/') && !value.startsWith('//') ? value : '/';
}

function signInError(error: unknown, t: (key: string) => string): string {
  if (error instanceof ApiError && error.status === 403 && error.title === 'HTTPS required') {
    return error.detail ?? t('errors.generic');
  }
  if (error instanceof ApiError && error.status === 403) {
    return t('signIn.webLibraryOff');
  }
  if (error instanceof ApiError && error.status === 429) {
    return t('signIn.throttled');
  }
  if (error instanceof ApiError && (error.status === 401 || error.status === 400)) {
    return t('signIn.refused');
  }
  return t('errors.generic');
}

interface SignInPageProps {
  area: 'admin' | 'library';
}

function ReaderNotice({ webLibrary }: { webLibrary: boolean }): ReactNode {
  const { t } = useTranslation();
  if (webLibrary) {
    return <ExternalRedirect to="/library/" />;
  }
  return (
    <AuthPage title={t('signIn.readerTitle')} description={t('signIn.readerNoAdmin')}>
      <span />
    </AuthPage>
  );
}

function sessionGate(
  pending: boolean,
  data: Session | undefined,
  area: SignInPageProps['area'],
  next: string | null,
): ReactNode {
  if (pending) {
    return <Loading />;
  }
  if (data?.setupRequired === true) {
    if (area === 'library') {
      return <ExternalRedirect to="/admin/setup" />;
    }
    return <Navigate to="/setup" replace />;
  }
  const signedIn = data?.authenticated === true;
  if (isAdmin(data) || (area === 'library' && signedIn)) {
    return <Navigate to={safeNext(next)} replace />;
  }
  if (signedIn) {
    return <ReaderNotice webLibrary={data.webLibrary} />;
  }
  return null;
}

export function SignInPage({ area }: SignInPageProps): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const signIn = useSignIn();
  const [params] = useSearchParams();
  const [userName, setUserName] = useState('');
  const [password, setPassword] = useState('');
  const [rememberMe, setRememberMe] = useState(false);
  const gate = sessionGate(session.isPending, session.data, area, params.get('next'));
  if (gate !== null) {
    return gate;
  }
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    signIn.mutate({ userName: userName.trim(), password, rememberMe });
  };
  return (
    <AuthPage
      title={area === 'library' ? t('signIn.libraryTitle') : t('signIn.title')}
      description={area === 'library' ? t('signIn.libraryDescription') : t('signIn.description')}
    >
      <form className={formStyles.authForm} onSubmit={submit} noValidate>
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
        <Field
          label={t('signIn.password')}
          hint={area === 'library' ? t('signIn.passwordlessHint') : undefined}
        >
          {({ id, describedBy }) => (
            <input
              id={id}
              className={styles.input}
              type="password"
              aria-describedby={describedBy}
              autoComplete="current-password"
              value={password}
              onChange={(event) => {
                setPassword(event.target.value);
              }}
            />
          )}
        </Field>
        <Checkbox
          label={t('signIn.rememberMe')}
          hint={t('signIn.rememberMeHint')}
          checked={rememberMe}
          onChange={setRememberMe}
        />
        <div className={formStyles.authActions}>
          <button
            type="submit"
            className={styles.primary}
            disabled={signIn.isPending || userName.trim() === ''}
          >
            <Icon name="lock" size={18} />
            {signIn.isPending ? t('signIn.signingIn') : t('signIn.submit')}
          </button>
        </div>
      </form>
    </AuthPage>
  );
}
