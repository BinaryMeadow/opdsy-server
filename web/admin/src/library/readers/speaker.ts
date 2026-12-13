import type { Chunk, TextMap } from './readAloud';
import { chunkText, collectText, firstVisible, rangeFor, wordLength } from './readAloud';
import type { NaturalHandlers, NaturalPlayer } from './naturalPlayer';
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
    win.scrollBy({
      top: rect.top - height * 0.3,
      behavior: win.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth',
    });
  }
}

interface SpeakerState {
  options: SpeakerOptions;
  synth: SpeechSynthesis | null;
  natural: NaturalPlayer;
  naturalVoice: string | null;
  generation: number;
  map: TextMap | null;
  chunks: Chunk[];
  offset: number;
}

function view(state: SpeakerState): (Window & HighlightWindow) | null {
  return (
    (state.options.frame()?.contentWindow as (Window & HighlightWindow) | null | undefined) ?? null
  );
}

function clear(state: SpeakerState): void {
  view(state)?.CSS?.highlights?.delete(HIGHLIGHT);
}

function highlight(state: SpeakerState, start: number, length: number): void {
  const win = view(state);
  if (win === null || state.map === null) {
    return;
  }
  const range = rangeFor(state.map, start, start + length);
  if (range === null) {
    return;
  }
  if (win.CSS?.highlights !== undefined && win.Highlight !== undefined) {
    win.CSS.highlights.set(HIGHLIGHT, new win.Highlight(range));
  }
  follow(win, range);
}

function ensure(state: SpeakerState): boolean {
  const body = state.options.frame()?.contentDocument?.body ?? null;
  if (state.map === null && body !== null) {
    state.map = collectText(body);
    state.chunks = chunkText(state.map.text);
  }
  return state.map !== null && state.chunks.length > 0;
}

function finish(state: SpeakerState): void {
  state.generation += 1;
  clear(state);
  state.offset = 0;
  state.options.onFinished();
}

function silence(state: SpeakerState): void {
  state.synth?.cancel();
  state.natural.cancel();
  state.naturalVoice = null;
}

function fail(state: SpeakerState): void {
  state.generation += 1;
  silence(state);
  clear(state);
  state.options.onFailed();
}

function createUtterance(text: string, { rate, voice }: SpeakerSettings): SpeechSynthesisUtterance {
  const utterance = new SpeechSynthesisUtterance(text);
  utterance.rate = rate;
  if (voice !== null) {
    utterance.voice = voice;
    utterance.lang = voice.lang;
  }
  return utterance;
}

interface Turn {
  current: number;
  start: number;
  chunk: Chunk;
}

function speakBrowser(state: SpeakerState, { current, start, chunk }: Turn, text: string): void {
  if (state.synth === null) {
    finish(state);
    return;
  }
  const utterance = createUtterance(text.slice(start, chunk.end), state.options.settings());
  utterance.onboundary = (event) => {
    if (current !== state.generation || (event.name !== '' && event.name !== 'word')) {
      return;
    }
    state.offset = start + event.charIndex;
    highlight(
      state,
      state.offset,
      event.charLength > 0 ? event.charLength : wordLength(text, state.offset),
    );
  };
  utterance.onend = () => {
    if (current === state.generation) {
      speakFrom(state, chunk.end);
    }
  };
  state.synth.speak(utterance);
}

function naturalHandlers(state: SpeakerState, { current, start, chunk }: Turn): NaturalHandlers {
  return {
    onWord: (index, length) => {
      if (current === state.generation) {
        state.offset = start + index;
        highlight(state, state.offset, length);
      }
    },
    onEnd: () => {
      if (current === state.generation) {
        speakFrom(state, chunk.end);
      }
    },
    onError: () => {
      if (current === state.generation) {
        fail(state);
      }
    },
  };
}

function speakNatural(state: SpeakerState, turn: Turn, voice: string): void {
  const { start, chunk } = turn;
  const text = state.map?.text ?? '';
  const next = state.chunks[state.chunks.indexOf(chunk) + 1];
  state.naturalVoice = voice;
  state.natural.play(
    {
      text: text.slice(start, chunk.end),
      next: next === undefined ? null : text.slice(next.start, next.end),
      voice,
      rate: state.options.settings().rate,
    },
    naturalHandlers(state, turn),
  );
}

function speakFrom(state: SpeakerState, at: number): void {
  state.generation += 1;
  const current = state.generation;
  const chunk = state.chunks.find((item) => item.end > at);
  const voice = state.options.settings().natural;
  if (state.map === null || chunk === undefined || voice === null) {
    silence(state);
  } else {
    // natural.play replaces the current audio itself; cancelling here would abort the
    // prefetched next chunk and force a full re-synthesis at every chunk boundary.
    state.synth?.cancel();
  }
  if (state.map === null || chunk === undefined) {
    finish(state);
    return;
  }
  const start = Math.max(at, chunk.start);
  state.offset = start;
  highlight(state, start, wordLength(state.map.text, start));
  if (voice === null) {
    speakBrowser(state, { current, start, chunk }, state.map.text);
  } else {
    speakNatural(state, { current, start, chunk }, voice);
  }
}

function naturalActive(state: SpeakerState): boolean {
  return state.naturalVoice !== null && state.naturalVoice === state.options.settings().natural;
}

function continueSpeaking(state: SpeakerState): void {
  if (ensure(state)) {
    speakFrom(state, state.offset);
  }
}

export function createSpeaker(options: SpeakerOptions): Speaker {
  const state: SpeakerState = {
    options,
    synth: speechSupported() ? window.speechSynthesis : null,
    natural: createNaturalPlayer(),
    naturalVoice: null,
    generation: 0,
    map: null,
    chunks: [],
    offset: 0,
  };
  return {
    start: (fromVisible) => {
      if (!ensure(state) || state.map === null) {
        return false;
      }
      speakFrom(
        state,
        fromVisible ? firstVisible(state.map, view(state)?.innerHeight ?? 0) : state.offset,
      );
      return true;
    },
    resume: () => {
      if (naturalActive(state) && state.natural.resume()) {
        return;
      }
      continueSpeaking(state);
    },
    pause: () => {
      if (state.naturalVoice !== null) {
        state.natural.pause();
        return;
      }
      state.generation += 1;
      state.synth?.cancel();
    },
    stop: () => {
      state.generation += 1;
      silence(state);
      clear(state);
      state.offset = 0;
    },
    reset: () => {
      state.generation += 1;
      silence(state);
      state.map = null;
      state.chunks = [];
      state.offset = 0;
    },
    restart: () => {
      if (naturalActive(state)) {
        state.natural.setRate(state.options.settings().rate);
        return;
      }
      continueSpeaking(state);
    },
  };
}
