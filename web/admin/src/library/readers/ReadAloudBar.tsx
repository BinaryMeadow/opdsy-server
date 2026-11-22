import type { ReactNode, RefObject } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import tools from './tools.module.css';
import { ReaderButton } from './ReaderShell';
import { useReadAloud } from './useReadAloud';

const RATES = [0.75, 1, 1.25, 1.5, 1.75, 2];

interface ReadAloudBarProps {
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
  hasNext: boolean;
  onNextChapter: () => void;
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
        title={t('library.reader.readAloudHint')}
        onChange={(event) => {
          speech.setVoiceUri(event.target.value);
        }}
      >
        <option value="">{t('library.reader.voiceDefault')}</option>
        {speech.voices.map((voice) => (
          <option key={voice.voiceURI} value={voice.voiceURI}>
            {t('library.reader.voiceName', { name: voice.name, lang: voice.lang })}
          </option>
        ))}
      </select>
    </div>
  );
}
