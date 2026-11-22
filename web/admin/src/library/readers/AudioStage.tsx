import type { ReactNode, RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import styles from './audio.module.css';
import { AudioTransport, SpeedPicker } from './AudioControls';
import { AudioSeekBar } from './AudioSeekBar';
import type { AudioSegment } from './audioSegments';
import { Spectrum } from './Spectrum';

export interface AudioStageProps {
  audioRef: RefObject<HTMLAudioElement | null>;
  cover: string | null;
  title: string;
  author: string;
  heading: string;
  playing: boolean;
  segment: AudioSegment;
  absolute: number;
  duration: number;
  speed: number;
  onSpeed: (speed: number) => void;
  onSeekTo: (absolute: number) => void;
  onSeek: (delta: number) => void;
  onToggle: () => void;
  listed: boolean;
  children?: ReactNode;
}

function Artwork({ cover }: { cover: string | null }): ReactNode {
  return (
    <div className={styles.art}>
      <span className={styles.halo} aria-hidden="true" />
      {cover === null ? (
        <span className={styles.placeholder} aria-hidden="true">
          <Icon name="headphones" size={96} />
        </span>
      ) : (
        <img className={styles.cover} src={cover} alt="" />
      )}
    </div>
  );
}

export function AudioStage(props: AudioStageProps): ReactNode {
  const { t } = useTranslation();
  const { playing, listed } = props;
  const spectrum = <Spectrum audioRef={props.audioRef} playing={playing} />;
  return (
    <section
      className={cx(styles.stage, listed && styles.listed)}
      aria-label={t('library.reader.nowPlaying')}
    >
      <div className={styles.visual}>
        <Artwork cover={props.cover} />
        {listed ? spectrum : null}
      </div>
      <div className={styles.console}>
        {listed ? null : spectrum}
        <div className={styles.details}>
          <p className={styles.status} aria-live="polite">
            {playing ? t('library.reader.nowPlaying') : t('library.reader.paused')}
          </p>
          <p className={styles.heading}>{props.heading}</p>
          <p className={styles.book}>
            {props.heading === props.title ? null : <span>{props.title}</span>}
            {props.author === '' ? null : <span className={styles.author}>{props.author}</span>}
          </p>
        </div>
        <AudioSeekBar segment={props.segment} absolute={props.absolute} onSeek={props.onSeekTo} />
        <AudioTransport playing={playing} onSeek={props.onSeek} onToggle={props.onToggle} />
        <SpeedPicker
          speed={props.speed}
          onSpeed={props.onSpeed}
          elapsed={props.absolute}
          total={props.duration}
        />
        {props.children}
      </div>
    </section>
  );
}
