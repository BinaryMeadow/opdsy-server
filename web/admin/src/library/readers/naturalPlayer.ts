import { fetchSpeech } from './speech';
import { markAt, wordMarks } from './wordMarks';

export interface NaturalHandlers {
  onWord: (start: number, length: number) => void;
  onEnd: () => void;
  onError: (error: unknown) => void;
}

export interface NaturalRequest {
  text: string;
  next: string | null;
  voice: string;
  rate: number;
}

export interface NaturalPlayer {
  play: (request: NaturalRequest, handlers: NaturalHandlers) => void;
  pause: () => void;
  resume: () => boolean;
  setRate: (rate: number) => void;
  cancel: () => void;
}

interface Pending {
  blob: Promise<Blob>;
  controller: AbortController;
}

const EMPTY_WAV_BYTES = 44;

export function createNaturalPlayer(): NaturalPlayer {
  const pending = new Map<string, Pending>();
  let token = 0;
  let audio: HTMLAudioElement | null = null;
  let url: string | null = null;
  let frame = 0;
  let paused = false;
  let waiting = false;
  let speed = 1;

  const keyOf = (voice: string, text: string): string => `${voice}\n${text}`;

  const request = (voice: string, text: string): Pending => {
    const key = keyOf(voice, text);
    const existing = pending.get(key);
    if (existing !== undefined) {
      return existing;
    }
    const controller = new AbortController();
    const blob = fetchSpeech(text, voice, controller.signal);
    blob.catch(() => {
      pending.delete(key);
    });
    const entry = { blob, controller };
    pending.set(key, entry);
    return entry;
  };

  const keep = (keys: string[]): void => {
    for (const [key, entry] of pending) {
      if (!keys.includes(key)) {
        entry.controller.abort();
        pending.delete(key);
      }
    }
  };

  const release = (): void => {
    cancelAnimationFrame(frame);
    if (audio !== null) {
      audio.onended = null;
      audio.onerror = null;
      audio.pause();
      audio = null;
    }
    if (url !== null) {
      URL.revokeObjectURL(url);
      url = null;
    }
  };

  const track = (element: HTMLAudioElement, text: string, handlers: NaturalHandlers): void => {
    const marks = wordMarks(text);
    let last = -1;
    const tick = (): void => {
      if (element !== audio) {
        return;
      }
      const index = Number.isFinite(element.duration)
        ? markAt(marks, element.currentTime / element.duration)
        : 0;
      if (index !== last && index >= 0) {
        last = index;
        handlers.onWord(marks.starts[index] ?? 0, marks.lengths[index] ?? 1);
      }
      if (!element.paused) {
        frame = requestAnimationFrame(tick);
      }
    };
    element.onplaying = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(tick);
    };
  };

  const start = (blob: Blob, text: string, handlers: NaturalHandlers): void => {
    if (blob.size <= EMPTY_WAV_BYTES) {
      handlers.onEnd();
      return;
    }
    url = URL.createObjectURL(blob);
    const element = new Audio(url);
    audio = element;
    element.playbackRate = speed;
    track(element, text, handlers);
    element.onended = () => {
      release();
      handlers.onEnd();
    };
    element.onerror = () => {
      release();
      handlers.onError(element.error);
    };
    if (!paused) {
      element.play().catch((error: unknown) => {
        if (element === audio) {
          release();
          handlers.onError(error);
        }
      });
    }
  };

  return {
    play: ({ text, next, voice, rate }, handlers) => {
      token += 1;
      const current = token;
      paused = false;
      waiting = true;
      speed = rate;
      release();
      const key = keyOf(voice, text);
      keep(next === null ? [key] : [key, keyOf(voice, next)]);
      const entry = request(voice, text);
      entry.blob.then(
        (blob) => {
          pending.delete(key);
          if (current !== token) {
            return;
          }
          waiting = false;
          if (next !== null) {
            request(voice, next);
          }
          start(blob, text, handlers);
        },
        (error: unknown) => {
          if (current === token) {
            waiting = false;
            handlers.onError(error);
          }
        },
      );
    },
    pause: () => {
      paused = true;
      cancelAnimationFrame(frame);
      audio?.pause();
    },
    resume: () => {
      if (audio === null && !waiting) {
        return false;
      }
      paused = false;
      audio?.play().catch(() => undefined);
      return true;
    },
    setRate: (rate) => {
      speed = rate;
      if (audio !== null) {
        audio.playbackRate = rate;
      }
    },
    cancel: () => {
      token += 1;
      waiting = false;
      release();
      keep([]);
    },
  };
}
