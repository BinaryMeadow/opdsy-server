import type { ReactNode } from 'react';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { formatDuration } from '../../components/format';
import styles from './audio.module.css';
import type { AudioSegment } from './audioSegments';

interface AudioSeekBarProps {
  segment: AudioSegment;
  absolute: number;
  onSeek: (absolute: number) => void;
}

export function AudioSeekBar({ segment, absolute, onSeek }: AudioSeekBarProps): ReactNode {
  const { t } = useTranslation();
  const length = Math.max(segment.end - segment.start, 0);
  const elapsed = Math.min(Math.max(absolute - segment.start, 0), length);
  const fill = length > 0 ? (elapsed / length) * 100 : 0;
  const range = useRef<HTMLInputElement>(null);
  useEffect(() => {
    range.current?.style.setProperty('--fill', `${fill.toFixed(2)}%`);
  }, [fill]);
  return (
    <div className={styles.seek}>
      <input
        type="range"
        className={styles.range}
        ref={range}
        min={0}
        max={Math.max(Math.floor(length), 1)}
        step={1}
        value={Math.floor(elapsed)}
        aria-label={t('library.reader.seek')}
        aria-valuetext={t('library.reader.elapsed', {
          elapsed: formatDuration(elapsed),
          total: formatDuration(length),
        })}
        onChange={(event) => {
          onSeek(segment.start + Number(event.target.value));
        }}
      />
      <div className={styles.times}>
        <span>{formatDuration(elapsed)}</span>
        <span>{t('library.reader.remaining', { time: formatDuration(length - elapsed) })}</span>
      </div>
    </div>
  );
}
