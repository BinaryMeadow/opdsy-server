import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, useNavigate } from 'react-router';
import { toRequest, useLibraries, useSaveLibrary, useStartScan } from '../api/libraries';
import { isAdmin, useCompleteSetup, useSession } from '../api/session';
import type { LibraryRequest } from '../api/types';
import { ErrorMessage, Loading } from '../components/Feedback';
import { DisplayNameField } from '../components/DisplayNameField';
import { Field } from '../components/Field';
import { emptyLibrary, LibraryBasics, OrganisationFields } from '../components/LibraryFields';
import { NewPassword, passwordProblem } from '../components/NewPassword';
import type { PasswordDraft } from '../components/NewPassword';
import { AuthPage } from '../components/AuthPage';
import { Icon } from '../components/Icon';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';

const STEPS = ['account', 'library', 'organisation', 'scan'] as const;
type Step = (typeof STEPS)[number];

function AccountStep(): ReactNode {
  const { t } = useTranslation();
  const setup = useCompleteSetup();
  const [userName, setUserName] = useState('admin');
  const [displayName, setDisplayName] = useState('');
  const [password, setPassword] = useState<PasswordDraft>({ password: '', confirm: '' });
  const [submitted, setSubmitted] = useState(false);
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    setSubmitted(true);
    if (userName.trim() === '' || passwordProblem(password) !== null) {
      return;
    }
    setup.mutate({ userName: userName.trim(), password: password.password, displayName });
  };
  return (
    <Card title={t('setup.account.title')} icon="user">
      <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
        <p className={styles.muted}>{t('setup.account.description')}</p>
        {setup.isError ? <ErrorMessage error={setup.error} /> : null}
        <DisplayNameField value={displayName} onChange={setDisplayName} />
        <Field
          label={t('users.userName')}
          error={submitted && userName.trim() === '' ? t('users.userNameRequired') : undefined}
        >
          {({ id, describedBy, invalid }) => (
            <input
              id={id}
              className={styles.input}
              autoComplete="username"
              aria-describedby={describedBy}
              aria-invalid={invalid}
              required
              value={userName}
              onChange={(event) => {
                setUserName(event.target.value);
              }}
            />
          )}
        </Field>
        <NewPassword value={password} onChange={setPassword} showErrors={submitted} />
        <div>
          <button type="submit" className={styles.primary} disabled={setup.isPending}>
            {t('setup.account.submit')}
            <Icon name="arrow-right" size={18} className={styles.flip} />
          </button>
        </div>
      </form>
    </Card>
  );
}

interface LibraryStepProps {
  step: 'library' | 'organisation';
  onDone: (libraryId: number) => void;
  onBack: (() => void) | undefined;
}

function LibraryStep({ step, onDone, onBack }: LibraryStepProps): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const save = useSaveLibrary();
  const [draft, setDraft] = useState<LibraryRequest | null>(null);
  if (libraries.isPending) {
    return <Loading />;
  }
  const existing = libraries.data?.find((library) => library.editable) ?? null;
  const current =
    draft ??
    (existing === null
      ? { ...emptyLibrary(), name: t('setup.library.defaultName') }
      : toRequest(existing));
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    save.mutate(
      { id: existing?.id ?? null, request: current },
      {
        onSuccess: (result) => {
          onDone(result.id);
        },
      },
    );
  };
  return (
    <Card title={t(`setup.${step}.title`)} icon={step === 'library' ? 'folder' : 'organisation'}>
      <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
        <p className={styles.muted}>{t(`setup.${step}.description`)}</p>
        {save.isError ? <ErrorMessage error={save.error} /> : null}
        {step === 'library' ? (
          <LibraryBasics draft={current} onChange={setDraft} />
        ) : (
          <OrganisationFields draft={current} onChange={setDraft} />
        )}
        <div className={formStyles.actions}>
          {onBack === undefined ? null : (
            <button type="button" className={styles.button} onClick={onBack}>
              <Icon name="arrow-left" size={18} className={styles.flip} />
              {t('common.back')}
            </button>
          )}
          <button
            type="submit"
            className={styles.primary}
            disabled={save.isPending || current.name.trim() === ''}
          >
            {t('common.continue')}
            <Icon name="arrow-right" size={18} className={styles.flip} />
          </button>
        </div>
      </form>
    </Card>
  );
}

function ScanStep({
  libraryId,
  onBack,
}: {
  libraryId: number | null;
  onBack: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const scan = useStartScan();
  return (
    <Card title={t('setup.scan.title')} icon="radar">
      <p className={styles.muted}>{t('setup.scan.description')}</p>
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <div className={formStyles.actions}>
        <button type="button" className={styles.button} onClick={onBack}>
          <Icon name="arrow-left" size={18} className={styles.flip} />
          {t('common.back')}
        </button>
        <button
          type="button"
          className={styles.primary}
          disabled={scan.isPending}
          onClick={() => {
            scan.mutate(libraryId, {
              onSuccess: () => {
                void navigate('/', { replace: true });
              },
            });
          }}
        >
          <Icon name="sync" size={18} />
          {t('setup.scan.submit')}
        </button>
      </div>
    </Card>
  );
}

function stepClass(position: number, current: number): string | undefined {
  if (position === current) {
    return formStyles.stepCurrent;
  }
  return position < current ? formStyles.stepDone : formStyles.step;
}

function SetupSteps({ index }: { index: number }): ReactNode {
  const { t } = useTranslation();
  return (
    <ol className={formStyles.steps} aria-label={t('setup.progress')}>
      {STEPS.map((item, position) => (
        <li
          key={item}
          className={stepClass(position, index)}
          aria-current={position === index ? 'step' : undefined}
        >
          {t('setup.stepLabel', { number: position + 1, name: t(`setup.${item}.short`) })}
        </li>
      ))}
    </ol>
  );
}

interface CurrentStepProps {
  current: Step;
  libraryId: number | null;
  onStep: (step: Step) => void;
  onLibrary: (id: number) => void;
}

function CurrentStep({ current, libraryId, onStep, onLibrary }: CurrentStepProps): ReactNode {
  if (current === 'account') {
    return <AccountStep />;
  }
  if (current === 'scan') {
    return (
      <ScanStep
        libraryId={libraryId}
        onBack={() => {
          onStep('organisation');
        }}
      />
    );
  }
  return (
    <LibraryStep
      key={current}
      step={current}
      onBack={
        current === 'organisation'
          ? () => {
              onStep('library');
            }
          : undefined
      }
      onDone={(id) => {
        onLibrary(id);
        onStep(current === 'library' ? 'organisation' : 'scan');
      }}
    />
  );
}

export function SetupPage(): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const [step, setStep] = useState<Step | null>(null);
  const [libraryId, setLibraryId] = useState<number | null>(null);
  if (session.isPending) {
    return <Loading />;
  }
  const admin = isAdmin(session.data);
  if (session.data?.setupRequired !== true && !admin) {
    return <Navigate to="/sign-in" replace />;
  }
  const current: Step = step ?? (admin ? 'library' : 'account');
  return (
    <AuthPage wide title={t('setup.title')} description={t('setup.description')}>
      <SetupSteps index={STEPS.indexOf(current)} />
      <CurrentStep
        current={current}
        libraryId={libraryId}
        onStep={setStep}
        onLibrary={setLibraryId}
      />
    </AuthPage>
  );
}
