import type { ReactNode, RefObject } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import tools from './tools.module.css';
import { ReaderButton } from './ReaderShell';
import type { ReadAloud } from './useReadAloud';
import { useReadAloud } from './useReadAloud';
import { voiceLabel } from '../../api/voices';
import type { ReaderVoice } from './speech';
import { NATURAL_PREFIX } from './speech';

const RATES = [0.75, 1, 1.25, 1.5, 1.75, 2];

interface ReadAloudBarProps {
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
  hasNext: boolean;
  onNextChapter: () => void;
}

function useNaturalName(): (voice: ReaderVoice, withAccent: boolean) => string {
  const { t } = useTranslation();
  return (voice, withAccent) => {
    const name = voiceLabel(voice, (id) => t('voices.speaker', { id }));
    return voice.accent === null || !withAccent
      ? name
      : t('library.reader.voiceName', { name, lang: voice.accent });
  };
}

function VoiceOptions({ speech }: { speech: ReadAloud }): ReactNode {
  const { t } = useTranslation();
  const naturalName = useNaturalName();
  const device = speech.voices.map((voice) => (
    <option key={voice.voiceURI} value={voice.voiceURI}>
      {t('library.reader.voiceName', { name: voice.name, lang: voice.lang })}
    </option>
  ));
  const fallback =
    speech.defaultNatural === null
      ? t('library.reader.voiceDefault')
      : t('library.reader.voiceDefaultNatural', {
          name: naturalName(speech.defaultNatural, false),
        });
  if (speech.naturalVoices.length === 0) {
    return (
      <>
        <option value="">{fallback}</option>
        {device}
      </>
    );
  }
  return (
    <>
      <option value="">{fallback}</option>
      <optgroup label={t('library.reader.naturalVoices')}>
        {speech.naturalVoices.map((voice) => (
          <option key={voice.key} value={NATURAL_PREFIX + voice.key}>
            {naturalName(voice, true)}
          </option>
        ))}
      </optgroup>
      {device.length === 0 ? null : (
        <optgroup label={t('library.reader.deviceVoices')}>{device}</optgroup>
      )}
    </>
  );
}

export function ReadAloudBar(props: ReadAloudBarProps): ReactNode {
  const { t } = useTranslation();
  const speech = useReadAloud(props);
  const rateId = useId();
  const voiceId = useId();
  const playing = speech.status === 'playing';
  return (
    <div
      className={tools.speechBar}
      role="group"
      aria-label={t('library.reader.readAloudBar')}
      data-testid="read-aloud"
      data-status={speech.status}
    >
      <ReaderButton
        icon={playing ? 'pause' : 'play'}
        label={playing ? t('library.reader.pause') : t('library.reader.speak')}
        onClick={playing ? speech.pause : speech.play}
      />
      <ReaderButton
        icon="stop"
        label={t('library.reader.stopSpeaking')}
        disabled={speech.status === 'idle'}
        onClick={speech.stop}
      />
      <label className={tools.speechLabel} htmlFor={rateId}>
        {t('library.reader.speed')}
      </label>
      <select
        id={rateId}
        className={tools.speechSelect}
        value={speech.rate}
        onChange={(event) => {
          speech.setRate(Number(event.target.value));
        }}
      >
        {RATES.map((value) => (
          <option key={value} value={value}>
            {t('library.reader.speedValue', { value })}
          </option>
        ))}
      </select>
      <label className={tools.speechLabel} htmlFor={voiceId}>
        {t('library.reader.voice')}
      </label>
      <select
        id={voiceId}
        className={tools.speechSelect}
        value={speech.voiceUri}
        title={
          speech.naturalVoices.length === 0
            ? t('library.reader.readAloudHint')
            : t('library.reader.readAloudNaturalHint')
        }
        onChange={(event) => {
          speech.setVoiceUri(event.target.value);
        }}
      >
        <VoiceOptions speech={speech} />
      </select>
      {speech.failed ? (
        <span className={tools.speechError} role="alert">
          {t('library.reader.naturalFailed')}
        </span>
      ) : null}
    </div>
  );
}
