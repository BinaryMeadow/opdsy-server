import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { formatDuration } from '../../components/format';
import { Icon } from '../../components/Icon';
import styles from './audio.module.css';

const SPEEDS = [0.75, 1, 1.25, 1.5, 1.75, 2];

interface TransportProps {
  playing: boolean;
  chapter: number;
  count: number;
  onSeek: (delta: number) => void;
  onStep: (delta: number) => void;
  onToggle: () => void;
}

export function AudioTransport(props: TransportProps): ReactNode {
  const { playing, chapter, count, onSeek, onStep, onToggle } = props;
  const { t } = useTranslation();
  const stepping = count > 1;
  return (
    <div className={styles.transport}>
      {stepping ? (
        <button
          type="button"
          className={styles.step}
          aria-label={t('library.reader.previousChapter')}
          title={t('library.reader.previousChapter')}
          disabled={chapter <= 0}
          onClick={() => {
            onStep(-1);
          }}
        >
          <Icon name="track-previous" size={20} />
        </button>
      ) : null}
      <button
        type="button"
        className={styles.skip}
        aria-label={t('library.reader.back30')}
        title={t('library.reader.back30')}
        onClick={() => {
          onSeek(-30);
        }}
      >
        <Icon name="skip-back" size={24} />
      </button>
      <button
        type="button"
        className={styles.play}
        aria-label={playing ? t('library.reader.pause') : t('library.reader.play')}
        onClick={onToggle}
      >
        <Icon name={playing ? 'pause' : 'play'} size={36} />
      </button>
      <button
        type="button"
        className={styles.skip}
        aria-label={t('library.reader.forward30')}
        title={t('library.reader.forward30')}
        onClick={() => {
          onSeek(30);
        }}
      >
        <Icon name="skip-forward" size={24} />
      </button>
      {stepping ? (
        <button
          type="button"
          className={styles.step}
          aria-label={t('library.reader.nextChapter')}
          title={t('library.reader.nextChapter')}
          disabled={chapter >= count - 1}
          onClick={() => {
            onStep(1);
          }}
        >
          <Icon name="track-next" size={20} />
        </button>
      ) : null}
    </div>
  );
}

interface SpeedPickerProps {
  speed: number;
  onSpeed: (speed: number) => void;
  elapsed: number;
  total: number;
}

export function SpeedPicker({ speed, onSpeed, elapsed, total }: SpeedPickerProps): ReactNode {
  const { t } = useTranslation();
  const speedId = useId();
  return (
    <div className={styles.speed}>
      <span className={styles.speedControl}>
        <label htmlFor={speedId}>{t('library.reader.speed')}</label>
        <select
          id={speedId}
          className={styles.speedSelect}
          value={speed}
          onChange={(event) => {
            onSpeed(Number(event.target.value));
          }}
        >
          {SPEEDS.map((value) => (
            <option key={value} value={value}>
              {t('library.reader.speedValue', { value })}
            </option>
          ))}
        </select>
      </span>
      <span className={styles.total}>
        {t('library.reader.elapsed', {
          elapsed: formatDuration(elapsed),
          total: formatDuration(total),
        })}
      </span>
    </div>
  );
}
