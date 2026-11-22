import type { ReactNode, RefObject, SyntheticEvent } from 'react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { publicationPath } from '../api';
import type { AudioPoint, ProgressionDocument } from '../progression';
import { audioPoint, audioPosition } from '../progression';
import type { WebAudiobook } from '../types';
import { cx } from '../../components/format';
import styles from './audio.module.css';
import { ReaderShell } from './ReaderShell';
import { AudioContents } from './AudioContents';
import { chapterStep, segmentAt, trackAt } from './audioSegments';
import { AudioStage } from './AudioStage';
import { useMediaSession } from './useMediaSession';
import { isRate, usePreference } from './usePreference';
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
  play: () => void;
  pause: () => void;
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
  const play = useCallback(() => {
    void audioRef.current?.play().catch(() => undefined);
  }, [audioRef]);
  const pause = useCallback(() => {
    audioRef.current?.pause();
  }, [audioRef]);
  const toggle = useCallback(() => {
    if (audioRef.current?.paused === true) {
      play();
    } else {
      pause();
    }
  }, [audioRef, play, pause]);
  return { seek, toggle, play, pause };
}

interface AudioEventsInput {
  point: AudioPoint;
  setPoint: (point: AudioPoint) => void;
  setClock: (time: number) => void;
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
  const { point, setPoint, setClock, tracks, speed, resumeRef, autoplayRef, choose, setPlaying } =
    input;
  const resume = (element: HTMLAudioElement): boolean => {
    const time = resumeRef.current;
    if (time === null || element.readyState === 0) {
      return false;
    }
    resumeRef.current = null;
    if (time > 0) {
      element.currentTime = time;
    }
    return true;
  };
  return {
    onLoadedMetadata: (event) => {
      const element = event.currentTarget;
      element.playbackRate = speed;
      resume(element);
      if (autoplayRef.current) {
        autoplayRef.current = false;
        void element.play().catch(() => undefined);
      }
    },
    onTimeUpdate: (event) => {
      if (resume(event.currentTarget)) {
        return;
      }
      const time = event.currentTarget.currentTime;
      setClock(time);
      if (Math.abs(time - point.time) >= 5) {
        setPoint({ track: point.track, time });
      }
    },
    onPause: (event) => {
      setPlaying(false);
      setPoint({ track: point.track, time: event.currentTarget.currentTime });
    },
    onPlay: (event) => {
      resume(event.currentTarget);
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
  const [point, setPointState] = useState<AudioPoint>(() => audioPoint(initial, tracks));
  const [clock, setClock] = useState(point.time);
  const setPoint = useCallback((next: AudioPoint) => {
    setPointState(next);
    setClock(next.time);
  }, []);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = usePreference<number>('audio.speed', 1, isRate);
  const audioRef = useRef<HTMLAudioElement>(null);
  const resumeRef = useRef<number | null>(point.time);
  const autoplayRef = useRef(false);
  return {
    tracks,
    point,
    setPoint,
    clock,
    setClock,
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
  const { seek, toggle, play, pause } = useAudioControls(audioRef);
  const { choose, step } = useTrackChooser({
    audioRef,
    current: point.track,
    count: tracks.length,
    setPoint,
    resumeRef,
    autoplayRef,
  });
  const events = useAudioEvents({ ...model, choose });
  const seekTo = useCallback(
    (absolute: number) => {
      const index = trackAt(book, absolute);
      choose(index, absolute - (tracks[index]?.start ?? 0), playing);
    },
    [book, choose, playing, tracks],
  );
  useMediaSession({
    title,
    author,
    cover,
    playing,
    onPlay: play,
    onPause: pause,
    onSeek: seek,
    onTrack: (delta) => {
      const target = chapterStep(book, (track?.start ?? 0) + model.clock, delta);
      if (target === null) {
        step(delta);
      } else {
        seekTo(target);
      }
    },
  });

  useEffect(() => {
    if (audioRef.current !== null) {
      audioRef.current.playbackRate = speed;
    }
  }, [audioRef, speed, source]);

  useEffect(() => {
    save(audioPosition(point, tracks));
  }, [save, point, tracks]);
  return { ...model, track, source, seek, seekTo, toggle, choose, events };
}

export function AudioReader(props: AudioReaderProps): ReactNode {
  const { publicationId, title, author, cover, book } = props;
  const { t } = useTranslation();
  const player = useAudioPlayer(props);
  const { tracks, point, clock, playing, track, audioRef, source, events } = player;
  const absolute = (track?.start ?? 0) + clock;
  const progress = book.duration > 0 ? absolute / book.duration : 0;
  const segment = segmentAt(book, point.track, absolute);
  const heading =
    segment.title ?? t('library.reader.track', { number: point.track + 1, count: tracks.length });
  return (
    <ReaderShell publicationId={publicationId} title={title} progress={progress}>
      <div className={cx(styles.player, playing && styles.playing)}>
        <AudioStage
          audioRef={audioRef}
          cover={cover}
          title={title}
          author={author}
          heading={heading}
          playing={playing}
          segment={segment}
          absolute={absolute}
          duration={book.duration}
          speed={player.speed}
          onSpeed={player.setSpeed}
          onSeekTo={player.seekTo}
          onSeek={player.seek}
          onToggle={player.toggle}
          listed={book.chapters.length > 1 || book.tracks.length > 1}
        >
          <AudioContents
            book={book}
            current={point.track}
            absolute={absolute}
            playing={playing}
            onChoose={player.choose}
          />
        </AudioStage>
      </div>
      <audio ref={audioRef} src={source} preload="metadata" {...events}>
        <track kind="captions" />
      </audio>
    </ReaderShell>
  );
}
