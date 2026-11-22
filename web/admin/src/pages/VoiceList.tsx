import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { VoiceEntry, VoicePack } from '../api/voices';
import { useInstallVoice, useRemoveVoice } from '../api/voices';
import { Checkbox } from '../components/Field';
import { ErrorMessage } from '../components/Feedback';
import { formatBytes } from '../components/format';
import { Icon } from '../components/Icon';
import styles from '../styles/ui.module.css';

export function voiceLabel(voice: VoiceEntry, speaker: (id: string) => string): string {
  return voice.name ?? speaker(voice.id.replace(/^(vctk|cml-[a-z]+)-/, ''));
}

function VoiceRow({ packId, voice }: { packId: string; voice: VoiceEntry }): ReactNode {
  const { t } = useTranslation();
  const install = useInstallVoice();
  const remove = useRemoveVoice();
  const busy = install.isPending || remove.isPending;
  const label = voiceLabel(voice, (id) => t('voices.speaker', { id }));
  const error = install.error ?? remove.error;
  return (
    <tr data-testid={`voice-${voice.id}`}>
      <td>
        {label}
        {error === null ? null : <ErrorMessage error={error} />}
      </td>
      <td>{voice.gender === 'female' ? t('voices.female') : t('voices.male')}</td>
      <td>{voice.accent ?? t('voices.noAccent')}</td>
      <td>{formatBytes(voice.bytes)}</td>
      <td>
        {voice.installed ? (
          <button
            type="button"
            className={styles.ghost}
            disabled={busy}
            aria-label={t('voices.removeVoice', { name: label })}
            onClick={() => {
              remove.mutate({ packId, voiceId: voice.id });
            }}
          >
            <Icon name="trash" size={16} />
            {t('voices.remove')}
          </button>
        ) : (
          <button
            type="button"
            className={styles.button}
            disabled={busy}
            aria-label={t('voices.downloadVoice', { name: label })}
            onClick={() => {
              install.mutate({ packId, voiceId: voice.id });
            }}
          >
            <Icon name="download" size={16} />
            {install.isPending ? t('voices.downloading') : t('voices.download')}
          </button>
        )}
      </td>
    </tr>
  );
}

export function VoiceList({ pack }: { pack: VoicePack }): ReactNode {
  const { t } = useTranslation();
  const [showAll, setShowAll] = useState(false);
  const visible = showAll
    ? pack.voices
    : pack.voices.filter((voice) => voice.name !== null || voice.installed);
  return (
    <div className={styles.stack}>
      <Checkbox
        label={t('voices.showAll', { count: pack.voices.length })}
        checked={showAll}
        onChange={setShowAll}
        hint={t('voices.showAllHint')}
      />
      <div className={styles.tableWrap}>
        <table className={styles.table}>
          <thead>
            <tr>
              <th scope="col">{t('voices.voice')}</th>
              <th scope="col">{t('voices.gender')}</th>
              <th scope="col">{t('voices.accent')}</th>
              <th scope="col">{t('voices.size')}</th>
              <th scope="col">
                <span className={styles.visuallyHidden}>{t('voices.actions')}</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {visible.map((voice) => (
              <VoiceRow key={voice.id} packId={pack.id} voice={voice} />
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
