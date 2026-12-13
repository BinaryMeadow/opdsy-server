import type { ReactNode, RefObject, SyntheticEvent } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import styles from './audio.module.css';
import { AudioTransport, SpeedPicker } from './AudioControls';
import { AudioSeekBar } from './AudioSeekBar';
import type { AudioSegment } from './audioSegments';
import { Spectrum } from './Spectrum';

interface AudioStageProps {
  audioRef: RefObject<HTMLAudioElement | null>;
  cover: string | null;
  title: string;
  author: string;
  heading: string;
  playing: boolean;
  segment: AudioSegment;
  segmentCount: number;
  absolute: number;
  duration: number;
  speed: number;
  onSpeed: (speed: number) => void;
  onSeekTo: (absolute: number) => void;
  onSeek: (delta: number) => void;
  onStep: (delta: number) => void;
  onToggle: () => void;
}

type CoverShape = 'wide' | 'tall';

function shapeOf(event: SyntheticEvent<HTMLImageElement>): CoverShape {
  const { naturalWidth, naturalHeight } = event.currentTarget;
  return naturalHeight > naturalWidth ? 'tall' : 'wide';
}

function Artwork({ cover }: { cover: string | null }): ReactNode {
  const [shape, setShape] = useState<CoverShape>('wide');
  return (
    <div className={styles.art}>
      <span className={styles.halo} aria-hidden="true" />
      {cover === null ? (
        <span className={styles.placeholder} aria-hidden="true">
          <Icon name="headphones" size={96} />
        </span>
      ) : (
        <img
          className={styles.cover}
          src={cover}
          alt=""
          data-shape={shape}
          onLoad={(event) => {
            setShape(shapeOf(event));
          }}
        />
      )}
    </div>
  );
}

export function AudioStage(props: AudioStageProps): ReactNode {
  const { t } = useTranslation();
  const { playing } = props;
  return (
    <div className={cx(styles.player, playing && styles.playing)}>
      <section className={styles.stage} aria-label={t('library.reader.nowPlaying')}>
        <div className={styles.visual}>
          <Artwork cover={props.cover} />
        </div>
        <div className={styles.console}>
          <Spectrum audioRef={props.audioRef} playing={playing} />
          <div className={styles.details}>
            <p className={styles.status}>
              <span aria-live="polite">
                {playing ? t('library.reader.nowPlaying') : t('library.reader.paused')}
              </span>
              {props.segmentCount > 1 ? (
                <span className={styles.position}>
                  {t('library.reader.chapterOf', {
                    chapter: props.segment.index + 1,
                    count: props.segmentCount,
                  })}
                </span>
              ) : null}
            </p>
            <h2 className={styles.heading}>{props.heading}</h2>
            <p className={styles.book}>
              {props.heading === props.title ? null : <span>{props.title}</span>}
              {props.author === '' ? null : (
                <span>
                  {t('library.book.byline')} <span className={styles.author}>{props.author}</span>
                </span>
              )}
            </p>
          </div>
          <AudioSeekBar segment={props.segment} absolute={props.absolute} onSeek={props.onSeekTo} />
          <AudioTransport
            playing={playing}
            chapter={props.segment.index}
            count={props.segmentCount}
            onSeek={props.onSeek}
            onStep={props.onStep}
            onToggle={props.onToggle}
          />
          <SpeedPicker
            speed={props.speed}
            onSpeed={props.onSpeed}
            elapsed={props.absolute}
            total={props.duration}
          />
        </div>
      </section>
    </div>
  );
}
