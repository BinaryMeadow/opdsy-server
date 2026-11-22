import { useEffect, useRef } from 'react';

interface MediaSessionOptions {
  title: string;
  author: string;
  cover: string | null;
  playing: boolean;
  onPlay: () => void;
  onPause: () => void;
  onSeek: (delta: number) => void;
  onTrack: (delta: number) => void;
}

export function useMediaSession(options: MediaSessionOptions): void {
  const latest = useRef(options);
  useEffect(() => {
    latest.current = options;
  });
  const { title, author, cover, playing } = options;

  useEffect(() => {
    if (!('mediaSession' in navigator)) {
      return undefined;
    }
    const session = navigator.mediaSession;
    session.metadata = new MediaMetadata({
      title,
      artist: author,
      artwork: cover === null ? [] : [{ src: new URL(cover, window.location.origin).href }],
    });
    const handlers: [MediaSessionAction, MediaSessionActionHandler][] = [
      [
        'play',
        () => {
          latest.current.onPlay();
        },
      ],
      [
        'pause',
        () => {
          latest.current.onPause();
        },
      ],
      [
        'seekbackward',
        (details) => {
          latest.current.onSeek(-(details.seekOffset ?? 30));
        },
      ],
      [
        'seekforward',
        (details) => {
          latest.current.onSeek(details.seekOffset ?? 30);
        },
      ],
      [
        'previoustrack',
        () => {
          latest.current.onTrack(-1);
        },
      ],
      [
        'nexttrack',
        () => {
          latest.current.onTrack(1);
        },
      ],
    ];
    for (const [action, handler] of handlers) {
      try {
        session.setActionHandler(action, handler);
      } catch {
        continue;
      }
    }
    return () => {
      session.metadata = null;
      for (const [action] of handlers) {
        try {
          session.setActionHandler(action, null);
        } catch {
          continue;
        }
      }
    };
  }, [title, author, cover]);

  useEffect(() => {
    if ('mediaSession' in navigator) {
      navigator.mediaSession.playbackState = playing ? 'playing' : 'paused';
    }
  }, [playing]);
}
