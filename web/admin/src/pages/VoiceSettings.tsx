import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { VoicePack, VoiceProgress, VoiceStatus } from '../api/voices';
import {
  useInstallVoicePack,
  useRemoveVoicePack,
  useSetDefaultVoice,
  useVoices,
  voiceKey,
  voiceLabel,
} from '../api/voices';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { formatBytes } from '../components/format';
import { Icon } from '../components/Icon';
import { InfoTip } from '../components/InfoTip';
import styles from '../styles/ui.module.css';
import { VoiceList } from './VoiceList';

function useLanguageName(): (code: string) => string {
  const { i18n } = useTranslation();
  const names = new Intl.DisplayNames([i18n.language], { type: 'language' });
  return (code) => names.of(code) ?? code;
}

function PackProgress({ progress }: { progress: VoiceProgress }): ReactNode {
  const { t } = useTranslation();
  if (progress.state === 'failed') {
    return <Status message={progress.error ?? t('voices.failed')} tone="danger" />;
  }
  const percent = progress.total > 0 ? Math.floor((progress.received / progress.total) * 100) : 0;
  const label =
    progress.state === 'extracting'
      ? t('voices.extracting')
      : t('voices.downloadingPack', {
          percent,
          received: formatBytes(progress.received),
          total: formatBytes(progress.total),
        });
  return (
    <div className={styles.stack}>
      <progress className={styles.progress} max={100} value={percent} aria-label={label} />
      <Status message={label} />
    </div>
  );
}

function PackActions({ pack, busy }: { pack: VoicePack; busy: boolean }): ReactNode {
  const { t } = useTranslation();
  const install = useInstallVoicePack();
  const remove = useRemoveVoicePack();
  const [confirming, setConfirming] = useState(false);
  const language = useLanguageName()(pack.id);
  return (
    <>
      {install.isError ? <ErrorMessage error={install.error} /> : null}
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <div className={styles.row}>
        {pack.installed ? (
          <button
            type="button"
            className={styles.danger}
            disabled={busy || remove.isPending}
            onClick={() => {
              setConfirming(true);
            }}
          >
            <Icon name="trash" size={18} />
            {t('voices.removePack')}
          </button>
        ) : (
          <button
            type="button"
            className={styles.primary}
            disabled={busy || install.isPending}
            onClick={() => {
              install.mutate(pack.id);
            }}
          >
            <Icon name="download" size={18} />
            {t('voices.downloadPack', { size: formatBytes(pack.bytes) })}
          </button>
        )}
        <Status
          message={pack.installed ? t('voices.installed') : t('voices.notInstalled')}
          tone={pack.installed ? 'success' : 'neutral'}
        />
      </div>
      <ConfirmDialog
        open={confirming}
        title={t('voices.removeTitle', { language })}
        message={t('voices.removeMessage', { language })}
        confirmLabel={t('voices.removePack')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          remove.mutate(pack.id, {
            onSettled: () => {
              setConfirming(false);
            },
          });
        }}
      />
    </>
  );
}

function PackSection({ pack, status }: { pack: VoicePack; status: VoiceStatus }): ReactNode {
  const language = useLanguageName()(pack.id);
  const progress = status.progress?.packId === pack.id ? status.progress : null;
  const busy = status.progress !== null && status.progress.state !== 'failed';
  return (
    <section className={styles.stack} data-testid={`voice-pack-${pack.id}`} aria-label={language}>
      <h3 className={styles.cardTitle}>{language}</h3>
      {progress === null ? null : <PackProgress progress={progress} />}
      <PackActions pack={pack} busy={busy} />
      {pack.installed ? <VoiceList pack={pack} /> : null}
    </section>
  );
}

function DefaultVoice({ status }: { status: VoiceStatus }): ReactNode {
  const { t } = useTranslation();
  const save = useSetDefaultVoice();
  const languageName = useLanguageName();
  const options = status.packs.flatMap((pack) =>
    pack.installed
      ? pack.voices
          .filter((voice) => voice.installed)
          .map((voice) => ({
            key: voiceKey(pack.id, voice.id),
            label: `${voiceLabel(voice, (id) => t('voices.speaker', { id }))} (${languageName(pack.id)})`,
          }))
      : [],
  );
  if (options.length === 0) {
    return <p className={styles.notice}>{t('voices.noVoices')}</p>;
  }
  return (
    <Field label={t('voices.defaultVoice')} info={t('voices.defaultVoiceInfo')}>
      {({ id }) => (
        <select
          id={id}
          className={styles.input}
          value={status.defaultVoice ?? ''}
          disabled={save.isPending}
          onChange={(event) => {
            save.mutate(event.target.value);
          }}
        >
          {options.map((option) => (
            <option key={option.key} value={option.key}>
              {option.label}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}

function Attribution(): ReactNode {
  const { t } = useTranslation();
  return (
    <details>
      <summary>{t('voices.attribution')}</summary>
      <p className={styles.muted}>{t('voices.attributionModel')}</p>
      <p className={styles.muted}>{t('voices.attributionEnglish')}</p>
      <p className={styles.muted}>{t('voices.attributionOther')}</p>
    </details>
  );
}

export function VoiceSettings(): ReactNode {
  const { t } = useTranslation();
  const voices = useVoices();
  return (
    <div className={styles.stack} data-testid="voice-settings">
      <p className={styles.muted}>
        {t('voices.description')} <InfoTip label={t('voices.title')}>{t('voices.info')}</InfoTip>
      </p>
      <QueryState query={voices}>
        {(status) => (
          <>
            <DefaultVoice status={status} />
            {status.packs.map((pack) => (
              <PackSection key={pack.id} pack={pack} status={status} />
            ))}
          </>
        )}
      </QueryState>
      <Attribution />
    </div>
  );
}
