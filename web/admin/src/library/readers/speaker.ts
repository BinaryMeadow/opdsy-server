import type { Chunk, TextMap } from './readAloud';
import { chunkText, collectText, firstVisible, rangeFor, wordLength } from './readAloud';
import { createNaturalPlayer } from './naturalPlayer';

const HIGHLIGHT = 'opdsy-tts';

export interface SpeakerSettings {
  rate: number;
  voice: SpeechSynthesisVoice | null;
  natural: string | null;
}

export interface Speaker {
  start: (fromVisible: boolean) => boolean;
  resume: () => void;
  pause: () => void;
  stop: () => void;
  reset: () => void;
  restart: () => void;
}

interface SpeakerOptions {
  frame: () => HTMLIFrameElement | null;
  settings: () => SpeakerSettings;
  onFinished: () => void;
  onFailed: () => void;
}

interface HighlightWindow {
  CSS?: { highlights?: Map<string, unknown> };
  Highlight?: new (...ranges: Range[]) => unknown;
}

export function speechSupported(): boolean {
  return (
    typeof window !== 'undefined' &&
    'speechSynthesis' in window &&
    typeof window.SpeechSynthesisUtterance === 'function'
  );
}

function follow(win: Window, range: Range): void {
  const rect = range.getBoundingClientRect();
  const height = win.innerHeight;
  if (rect.top < height * 0.1 || rect.bottom > height * 0.85) {
    win.scrollBy({ top: rect.top - height * 0.3, behavior: 'smooth' });
  }
}

export function createSpeaker({ frame, settings, onFinished, onFailed }: SpeakerOptions): Speaker {
  const synth = speechSupported() ? window.speechSynthesis : null;
  const natural = createNaturalPlayer();
  let naturalVoice: string | null = null;
  let generation = 0;
  let map: TextMap | null = null;
  let chunks: Chunk[] = [];
  let offset = 0;

  const view = (): (Window & HighlightWindow) | null =>
    (frame()?.contentWindow as (Window & HighlightWindow) | null | undefined) ?? null;

  const clear = (): void => {
    view()?.CSS?.highlights?.delete(HIGHLIGHT);
  };

  const highlight = (start: number, length: number): void => {
    const win = view();
    if (win === null || map === null) {
      return;
    }
    const range = rangeFor(map, start, start + length);
    if (range === null) {
      return;
    }
    if (win.CSS?.highlights !== undefined && win.Highlight !== undefined) {
      win.CSS.highlights.set(HIGHLIGHT, new win.Highlight(range));
    }
    follow(win, range);
  };

  const ensure = (): boolean => {
    const body = frame()?.contentDocument?.body ?? null;
    if (map === null && body !== null) {
      map = collectText(body);
      chunks = chunkText(map.text);
    }
    return map !== null && chunks.length > 0;
  };

  const finish = (): void => {
    generation += 1;
    clear();
    offset = 0;
    onFinished();
  };

  const silence = (): void => {
    synth?.cancel();
    natural.cancel();
    naturalVoice = null;
  };

  const speakBrowser = (current: number, start: number, chunk: Chunk, text: string): void => {
    if (synth === null) {
      finish();
      return;
    }
    const utterance = new SpeechSynthesisUtterance(text.slice(start, chunk.end));
    const { rate, voice } = settings();
    utterance.rate = rate;
    if (voice !== null) {
      utterance.voice = voice;
      utterance.lang = voice.lang;
    }
    utterance.onboundary = (event) => {
      if (current !== generation || (event.name !== '' && event.name !== 'word')) {
        return;
      }
      offset = start + event.charIndex;
      highlight(offset, event.charLength > 0 ? event.charLength : wordLength(text, offset));
    };
    utterance.onend = () => {
      if (current === generation) {
        speakFrom(chunk.end);
      }
    };
    synth.speak(utterance);
  };

  const speakNatural = (current: number, start: number, chunk: Chunk, voice: string): void => {
    const text = map?.text ?? '';
    const next = chunks[chunks.indexOf(chunk) + 1];
    naturalVoice = voice;
    natural.play(
      {
        text: text.slice(start, chunk.end),
        next: next === undefined ? null : text.slice(next.start, next.end),
        voice,
        rate: settings().rate,
      },
      {
        onWord: (index, length) => {
          if (current === generation) {
            offset = start + index;
            highlight(offset, length);
          }
        },
        onEnd: () => {
          if (current === generation) {
            speakFrom(chunk.end);
          }
        },
        onError: () => {
          if (current === generation) {
            generation += 1;
            silence();
            clear();
            onFailed();
          }
        },
      },
    );
  };

  function speakFrom(at: number): void {
    generation += 1;
    const current = generation;
    silence();
    const chunk = chunks.find((item) => item.end > at);
    if (map === null || chunk === undefined) {
      finish();
      return;
    }
    const start = Math.max(at, chunk.start);
    offset = start;
    highlight(start, wordLength(map.text, start));
    const voice = settings().natural;
    if (voice === null) {
      speakBrowser(current, start, chunk, map.text);
    } else {
      speakNatural(current, start, chunk, voice);
    }
  }

  return {
    start: (fromVisible) => {
      if (!ensure() || map === null) {
        return false;
      }
      speakFrom(fromVisible ? firstVisible(map, view()?.innerHeight ?? 0) : offset);
      return true;
    },
    resume: () => {
      if (naturalVoice !== null && naturalVoice === settings().natural && natural.resume()) {
        return;
      }
      if (ensure()) {
        speakFrom(offset);
      }
    },
    pause: () => {
      if (naturalVoice !== null) {
        natural.pause();
        return;
      }
      generation += 1;
      synth?.cancel();
    },
    stop: () => {
      generation += 1;
      silence();
      clear();
      offset = 0;
    },
    reset: () => {
      generation += 1;
      silence();
      map = null;
      chunks = [];
      offset = 0;
    },
    restart: () => {
      if (naturalVoice !== null && naturalVoice === settings().natural) {
        natural.setRate(settings().rate);
        return;
      }
      if (ensure()) {
        speakFrom(offset);
      }
    },
  };
}
