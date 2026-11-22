import type { Chunk, TextMap } from './readAloud';
import { chunkText, collectText, firstVisible, rangeFor, wordLength } from './readAloud';

const HIGHLIGHT = 'opdsy-tts';

export interface SpeakerSettings {
  rate: number;
  voice: SpeechSynthesisVoice | null;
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

export function createSpeaker({ frame, settings, onFinished }: SpeakerOptions): Speaker {
  const synth = window.speechSynthesis;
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

  const speakFrom = (at: number): void => {
    generation += 1;
    const current = generation;
    synth.cancel();
    const chunk = chunks.find((item) => item.end > at);
    if (map === null || chunk === undefined) {
      finish();
      return;
    }
    const text = map.text;
    const start = Math.max(at, chunk.start);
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
    offset = start;
    highlight(start, wordLength(text, start));
    synth.speak(utterance);
  };

  return {
    start: (fromVisible) => {
      if (!ensure() || map === null) {
        return false;
      }
      speakFrom(fromVisible ? firstVisible(map, view()?.innerHeight ?? 0) : offset);
      return true;
    },
    resume: () => {
      if (ensure()) {
        speakFrom(offset);
      }
    },
    pause: () => {
      generation += 1;
      synth.cancel();
    },
    stop: () => {
      generation += 1;
      synth.cancel();
      clear();
      offset = 0;
    },
    reset: () => {
      map = null;
      chunks = [];
      offset = 0;
    },
    restart: () => {
      if (ensure()) {
        speakFrom(offset);
      }
    },
  };
}
