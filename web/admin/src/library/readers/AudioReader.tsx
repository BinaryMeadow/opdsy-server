import type { ReactNode, RefObject, SyntheticEvent } from 'react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { publicationPath } from '../api';
import type { AudioPoint, ProgressionDocument } from '../progression';
import { audioPoint, audioPosition } from '../progression';
import type { WebAudiobook } from '../types';
import styles from './reader.module.css';
import { ReaderShell } from './ReaderShell';
import { AudioContents } from './AudioContents';
import { AudioTransport, SpeedPicker } from './AudioControls';
import { useMediaSession } from './useMediaSession';
import { usePreference } from './usePreference';
import { useProgressionSaver } from './useProgressionSaver';

interface AudioReaderProps {
  publicationId: number;
  title: string;
  author: string;
  cover: string | null;
  book: WebAudiobook;
  initial: ProgressionDocument | null;
}

function trackHref(publicationId: number, fileId: number): string {
  return `${window.location.origin}/opds/v2/publications/${String(publicationId)}/files/${String(fileId)}`;
}

function useAudioControls(audioRef: RefObject<HTMLAudioElement | null>): {
  seek: (delta: number) => void;
  toggle: () => void;
} {
  const seek = useCallback(
    (delta: number) => {
      const element = audioRef.current;
      if (element !== null) {
        element.currentTime = Math.max(
          0,
          Math.min(element.currentTime + delta, element.duration || Infinity),
        );
      }
    },
    [audioRef],
  );
  const toggle = useCallback(() => {
    const element = audioRef.current;
    if (element === null) {
      return;
    }
    if (element.paused) {
      void element.play().catch(() => undefined);
    } else {
      element.pause();
    }
  }, [audioRef]);
  return { seek, toggle };
}

interface AudioEventsInput {
  point: AudioPoint;
  setPoint: (point: AudioPoint) => void;
  tracks: readonly { duration: number }[];
  speed: number;
  resumeRef: RefObject<number | null>;
  autoplayRef: RefObject<boolean>;
  choose: (index: number, time: number, play: boolean) => void;
  setPlaying: (playing: boolean) => void;
}

type AudioHandler = (event: SyntheticEvent<HTMLAudioElement>) => void;

function useAudioEvents(
  input: AudioEventsInput,
): Record<'onLoadedMetadata' | 'onTimeUpdate' | 'onPause' | 'onPlay' | 'onEnded', AudioHandler> {
  const { point, setPoint, tracks, speed, resumeRef, autoplayRef, choose, setPlaying } = input;
  return {
    onLoadedMetadata: (event) => {
      const element = event.currentTarget;
      element.playbackRate = speed;
      if (resumeRef.current !== null && resumeRef.current > 0) {
        element.currentTime = resumeRef.current;
      }
      resumeRef.current = null;
      if (autoplayRef.current) {
        autoplayRef.current = false;
        void element.play().catch(() => undefined);
      }
    },
    onTimeUpdate: (event) => {
      const time = event.currentTarget.currentTime;
      if (resumeRef.current === null && Math.abs(time - point.time) >= 5) {
        setPoint({ track: point.track, time });
      }
    },
    onPause: (event) => {
      setPlaying(false);
      setPoint({ track: point.track, time: event.currentTarget.currentTime });
    },
    onPlay: () => {
      setPlaying(true);
    },
    onEnded: () => {
      if (point.track < tracks.length - 1) {
        choose(point.track + 1, 0, true);
      } else {
        setPoint({ track: point.track, time: tracks[point.track]?.duration ?? point.time });
      }
    },
  };
}

interface ChooserInput {
  audioRef: RefObject<HTMLAudioElement | null>;
  current: number;
  count: number;
  setPoint: (point: AudioPoint) => void;
  resumeRef: RefObject<number | null>;
  autoplayRef: RefObject<boolean>;
}

function useTrackChooser(input: ChooserInput): {
  choose: (index: number, time: number, play: boolean) => void;
  step: (delta: number) => void;
} {
  const { audioRef, current, count, setPoint, resumeRef, autoplayRef } = input;
  const choose = useCallback(
    (index: number, time: number, play: boolean) => {
      const element = audioRef.current;
      if (element !== null && index === current && element.readyState > 0) {
        element.currentTime = time;
        if (play) {
          void element.play().catch(() => undefined);
        }
      } else {
        resumeRef.current = time;
        autoplayRef.current = play;
      }
      setPoint({ track: index, time });
    },
    [audioRef, autoplayRef, current, resumeRef, setPoint],
  );

  const step = useCallback(
    (delta: number) => {
      choose(Math.min(Math.max(current + delta, 0), count - 1), 0, true);
    },
    [choose, current, count],
  );
  return { choose, step };
}

function useAudioModel(
  publicationId: number,
  book: WebAudiobook,
  initial: ProgressionDocument | null,
) {
  const tracks = useMemo(
    () => book.tracks.map((track) => ({ ...track, href: trackHref(publicationId, track.fileId) })),
    [book.tracks, publicationId],
  );
  const [point, setPoint] = useState<AudioPoint>(() => audioPoint(initial, tracks));
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = usePreference<number>('audio.speed', 1);
  const audioRef = useRef<HTMLAudioElement>(null);
  const resumeRef = useRef<number | null>(point.time);
  const autoplayRef = useRef(false);
  return {
    tracks,
    point,
    setPoint,
    playing,
    setPlaying,
    speed,
    setSpeed,
    audioRef,
    resumeRef,
    autoplayRef,
  };
}

function useAudioPlayer({ publicationId, title, author, cover, book, initial }: AudioReaderProps) {
  const model = useAudioModel(publicationId, book, initial);
  const { tracks, point, setPoint, playing, speed, audioRef, resumeRef, autoplayRef } = model;
  const save = useProgressionSaver(publicationId);
  const track = tracks[point.track];
  const source =
    track === undefined
      ? undefined
      : publicationPath(publicationId, `/files/${String(track.fileId)}/inline`);
  const { seek, toggle } = useAudioControls(audioRef);
  const { choose, step } = useTrackChooser({
    audioRef,
    current: point.track,
    count: tracks.length,
    setPoint,
    resumeRef,
    autoplayRef,
  });
  const events = useAudioEvents({ ...model, choose });
  useMediaSession({ title, author, cover, playing, onToggle: toggle, onSeek: seek, onTrack: step });

  useEffect(() => {
    if (audioRef.current !== null) {
      audioRef.current.playbackRate = speed;
    }
  }, [audioRef, speed, source]);

  useEffect(() => {
    save(audioPosition(point, tracks));
  }, [save, point, tracks]);
  return { ...model, track, source, seek, toggle, choose, events };
}

export function AudioReader(props: AudioReaderProps): ReactNode {
  const { publicationId, title, cover, book } = props;
  const { t } = useTranslation();
  const player = useAudioPlayer(props);
  const { tracks, point, playing, speed, setSpeed, audioRef, track, source } = player;
  const absolute = (track?.start ?? 0) + point.time;
  const progress = book.duration > 0 ? absolute / book.duration : 0;
  return (
    <ReaderShell publicationId={publicationId} title={title} progress={progress}>
      <div className={styles.audio}>
        {cover === null ? null : <img className={styles.audioCover} src={cover} alt="" />}
        <p className={styles.audioTrack}>
          {track?.title ??
            t('library.reader.track', { number: point.track + 1, count: tracks.length })}
        </p>
        <audio
          ref={audioRef}
          src={source}
          className={styles.audioElement}
          controls
          preload="metadata"
          {...player.events}
        >
          <track kind="captions" />
        </audio>
        <AudioTransport playing={playing} onSeek={player.seek} onToggle={player.toggle} />
        <SpeedPicker speed={speed} onSpeed={setSpeed} elapsed={absolute} total={book.duration} />
        <AudioContents
          book={book}
          current={point.track}
          absolute={absolute}
          onChoose={player.choose}
        />
      </div>
    </ReaderShell>
  );
}
