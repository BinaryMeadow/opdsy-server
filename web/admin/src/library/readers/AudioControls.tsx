import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatDuration } from '../../components/format';
import { Icon } from '../../components/Icon';
import styles from './reader.module.css';
import { ReaderButton } from './ReaderShell';

const SPEEDS = [0.75, 1, 1.25, 1.5, 1.75, 2];

interface TransportProps {
  playing: boolean;
  onSeek: (delta: number) => void;
  onToggle: () => void;
}

export function AudioTransport({ playing, onSeek, onToggle }: TransportProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.transport}>
      <ReaderButton
        icon="skip-back"
        label={t('library.reader.back30')}
        onClick={() => {
          onSeek(-30);
        }}
      />
      <button
        type="button"
        className={cx(styles.tool, styles.play)}
        aria-label={playing ? t('library.reader.pause') : t('library.reader.play')}
        onClick={onToggle}
      >
        <Icon name={playing ? 'pause' : 'play'} size={28} />
      </button>
      <ReaderButton
        icon="skip-forward"
        label={t('library.reader.forward30')}
        onClick={() => {
          onSeek(30);
        }}
      />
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
      <span className={styles.pageLabel}>
        {t('library.reader.elapsed', {
          elapsed: formatDuration(elapsed),
          total: formatDuration(total),
        })}
      </span>
    </div>
  );
}
