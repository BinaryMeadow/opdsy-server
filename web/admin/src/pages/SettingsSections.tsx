import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useQueryClient } from '@tanstack/react-query';
import { sessionKey } from '../api/session';
import { useSaveSettings } from '../api/system';
import type { Settings } from '../api/system';
import { Checkbox, Field } from '../components/Field';
import { ErrorMessage, Status } from '../components/Feedback';
import styles from '../styles/ui.module.css';
import {
  incomingLabelKey,
  incomingOptions,
  intervalLabelKey,
  intervalOptions,
} from './scanIntervals';

export function WebLibrarySettings({ settings }: { settings: Settings }): ReactNode {
  const { t } = useTranslation();
  const save = useSaveSettings();
  const client = useQueryClient();
  const [enabled, setEnabled] = useState(settings.webLibrary);
  return (
    <div className={styles.stack} data-testid="web-library-settings">
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <Checkbox
        label={t('settings.webLibrary.enable')}
        info={t('info.webLibrary')}
        hint={
          settings.webLibraryConfigured
            ? t('settings.webLibrary.hint')
            : t('settings.webLibrary.disabledByConfiguration')
        }
        checked={enabled && settings.webLibraryConfigured}
        disabled={!settings.webLibraryConfigured || save.isPending}
        onChange={(webLibrary) => {
          setEnabled(webLibrary);
          save.mutate(
            { webLibrary },
            {
              onSuccess: () => {
                void client.invalidateQueries({ queryKey: sessionKey });
              },
              onError: () => {
                setEnabled(!webLibrary);
              },
            },
          );
        }}
      />
      {settings.webLibraryConfigured && enabled ? (
        <p className={styles.muted}>
          <a href="/library/">{t('settings.webLibrary.open')}</a>
        </p>
      ) : null}
    </div>
  );
}

export function ScanSettings({ settings }: { settings: Settings }): ReactNode {
  const { t } = useTranslation();
  const save = useSaveSettings();
  const [watcher, setWatcher] = useState(settings.watcherEnabled);
  const [frequency, setFrequency] = useState(settings.reconciliationInterval);
  const [incoming, setIncoming] = useState(settings.incomingInterval);
  const options = intervalOptions(settings.reconciliationDefault, settings.reconciliationInterval);
  const incomingChoices = incomingOptions(settings.incomingDefault, settings.incomingInterval);
  return (
    <div className={styles.stack} data-testid="scan-settings">
      <p className={styles.muted}>{t('settings.scanning.description')}</p>
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <Checkbox
        label={t('settings.watcher')}
        info={t('info.watcher')}
        hint={t('settings.scanning.watcherHint')}
        checked={watcher}
        disabled={save.isPending}
        onChange={(watcherEnabled) => {
          setWatcher(watcherEnabled);
          save.mutate(
            { watcherEnabled },
            {
              onError: () => {
                setWatcher(!watcherEnabled);
              },
            },
          );
        }}
      />
      <Field
        label={t('settings.scanning.frequency')}
        info={t('info.frequency')}
        hint={t('settings.scanning.frequencyHint', {
          value: t(intervalLabelKey(settings.reconciliationDefault), {
            value: settings.reconciliationDefault,
          }),
        })}
      >
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            value={frequency}
            disabled={save.isPending}
            onChange={(event) => {
              const previous = frequency;
              const reconciliationInterval = event.target.value;
              setFrequency(reconciliationInterval);
              save.mutate(
                { reconciliationInterval },
                {
                  onError: () => {
                    setFrequency(previous);
                  },
                },
              );
            }}
          >
            {options.map((value) => (
              <option key={value} value={value}>
                {t(intervalLabelKey(value), { value })}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Field
        label={t('settings.scanning.incoming')}
        info={t('info.incoming')}
        hint={t('settings.scanning.incomingHint', {
          value: t(incomingLabelKey(settings.incomingDefault), { value: settings.incomingDefault }),
        })}
      >
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            value={incoming}
            disabled={save.isPending}
            data-testid="incoming-interval"
            onChange={(event) => {
              const previous = incoming;
              const incomingInterval = event.target.value;
              setIncoming(incomingInterval);
              save.mutate(
                { incomingInterval },
                {
                  onError: () => {
                    setIncoming(previous);
                  },
                },
              );
            }}
          >
            {incomingChoices.map((value) => (
              <option key={value} value={value}>
                {t(incomingLabelKey(value), { value })}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Status tone="success" message={save.isSuccess ? t('settings.scanning.saved') : null} />
    </div>
  );
}
