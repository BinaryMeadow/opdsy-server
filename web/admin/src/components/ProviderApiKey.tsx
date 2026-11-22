import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { MetadataProviderSettings, ProviderTestResult } from '../api/metadata';
import { useTestProvider, useUpdateMetadataSettings } from '../api/metadata';
import styles from '../styles/ui.module.css';
import { ConfirmDialog } from './ConfirmDialog';
import { ErrorMessage, Status } from './Feedback';
import { Field } from './Field';

interface Props {
  provider: MetadataProviderSettings;
  online: boolean;
}

function KeyForm({
  provider,
  onDone,
}: {
  provider: MetadataProviderSettings;
  onDone: (() => void) | null;
}): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateMetadataSettings();
  const [value, setValue] = useState('');
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    const apiKey = value.trim();
    if (apiKey === '') {
      return;
    }
    update.mutate(
      { providers: { [provider.id]: { apiKey } } },
      {
        onSuccess: () => {
          setValue('');
          onDone?.();
        },
      },
    );
  };
  return (
    <form className={styles.stack} onSubmit={submit} noValidate>
      <Field
        label={t('suggestions.keys.label', { name: provider.name })}
        hint={t('suggestions.keys.hint')}
      >
        {({ id, describedBy }) => (
          <input
            id={id}
            type="password"
            autoComplete="off"
            spellCheck={false}
            className={styles.input}
            aria-describedby={describedBy}
            value={value}
            onChange={(event) => {
              setValue(event.target.value);
            }}
          />
        )}
      </Field>
      <div className={styles.row}>
        <button
          type="submit"
          className={styles.primary}
          disabled={update.isPending || value.trim() === ''}
        >
          {t('suggestions.keys.save')}
        </button>
        {onDone === null ? null : (
          <button type="button" className={styles.button} onClick={onDone}>
            {t('common.cancel')}
          </button>
        )}
        <a href={provider.termsUrl} rel="noreferrer">
          {t('suggestions.keys.getKey', { name: provider.name })}
        </a>
      </div>
      {update.isError ? <ErrorMessage error={update.error} /> : null}
    </form>
  );
}

function testMessage(
  result: ProviderTestResult | undefined,
  name: string,
  t: TFunction,
): string | null {
  if (result === undefined) {
    return null;
  }
  return result.ok
    ? t('suggestions.keys.testOk', { name })
    : (result.message ?? t('suggestions.keys.testFailed'));
}

function testTone(result: ProviderTestResult | undefined): 'neutral' | 'success' | 'danger' {
  if (result === undefined) {
    return 'neutral';
  }
  return result.ok ? 'success' : 'danger';
}

function SavedKey({ provider, online, onReplace }: Props & { onReplace: () => void }): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateMetadataSettings();
  const test = useTestProvider();
  const [confirming, setConfirming] = useState(false);
  const fromConfiguration = provider.apiKeySource === 'configuration';
  const result = test.data;
  return (
    <div className={styles.stack}>
      <p className={styles.muted}>
        {t(fromConfiguration ? 'suggestions.keys.configured' : 'suggestions.keys.saved', {
          name: provider.name,
          hint: provider.apiKeyHint ?? '****',
        })}
      </p>
      <div className={styles.row}>
        {fromConfiguration ? null : (
          <>
            <button
              type="button"
              className={styles.button}
              onClick={() => {
                onReplace();
              }}
            >
              {t('suggestions.keys.replace')}
            </button>
            <button
              type="button"
              className={styles.button}
              disabled={update.isPending}
              onClick={() => {
                setConfirming(true);
              }}
            >
              {t('suggestions.keys.remove')}
            </button>
          </>
        )}
        <button
          type="button"
          className={styles.button}
          disabled={!online || !provider.enabled || test.isPending}
          title={!online || !provider.enabled ? t('suggestions.keys.testDisabled') : undefined}
          onClick={() => {
            test.mutate(provider.id);
          }}
        >
          {t('suggestions.keys.test')}
        </button>
        <Status message={testMessage(result, provider.name, t)} tone={testTone(result)} />
      </div>
      {test.isError ? <ErrorMessage error={test.error} /> : null}
      {update.isError ? <ErrorMessage error={update.error} /> : null}
      <ConfirmDialog
        open={confirming}
        title={t('suggestions.keys.removeTitle', { name: provider.name })}
        message={t('suggestions.keys.removeMessage', { name: provider.name })}
        confirmLabel={t('suggestions.keys.remove')}
        destructive
        busy={update.isPending}
        onConfirm={() => {
          update.mutate(
            { providers: { [provider.id]: { apiKey: '' } } },
            {
              onSettled: () => {
                setConfirming(false);
              },
            },
          );
        }}
        onCancel={() => {
          setConfirming(false);
        }}
      />
    </div>
  );
}

export function ProviderApiKey({ provider, online }: Props): ReactNode {
  const [replacing, setReplacing] = useState(false);
  if (!provider.acceptsApiKey) {
    return null;
  }
  if (provider.apiKeySet && !replacing) {
    return (
      <SavedKey
        provider={provider}
        online={online}
        onReplace={() => {
          setReplacing(true);
        }}
      />
    );
  }
  return (
    <KeyForm
      provider={provider}
      onDone={
        replacing
          ? () => {
              setReplacing(false);
            }
          : null
      }
    />
  );
}
