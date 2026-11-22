import type { RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Speaker, SpeakerSettings } from './speaker';
import { createSpeaker, speechSupported } from './speaker';
import { isRate, usePreference } from './usePreference';
import type { ReaderVoice, ReaderVoices } from './speech';
import { NATURAL_PREFIX, useReaderVoices } from './speech';

export type SpeechStatus = 'idle' | 'playing' | 'paused';

interface ReadAloudOptions {
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
  hasNext: boolean;
  onNextChapter: () => void;
}

export interface ReadAloud {
  status: SpeechStatus;
  rate: number;
  setRate: (rate: number) => void;
  voiceUri: string;
  setVoiceUri: (uri: string) => void;
  voices: SpeechSynthesisVoice[];
  naturalVoices: ReaderVoice[];
  defaultNatural: ReaderVoice | null;
  failed: boolean;
  play: () => void;
  pause: () => void;
  stop: () => void;
}

interface Live extends SpeakerSettings {
  hasNext: boolean;
  onNextChapter: () => void;
  status: SpeechStatus;
}

function naturalKey(voiceUri: string, natural: ReaderVoices | undefined): string | null {
  if (voiceUri.startsWith(NATURAL_PREFIX)) {
    const key = voiceUri.slice(NATURAL_PREFIX.length);
    if (natural?.voices.some((voice) => voice.key === key) === true) {
      return key;
    }
  } else if (voiceUri !== '') {
    return null;
  }
  return natural?.defaultVoice ?? null;
}

function readVoices(): SpeechSynthesisVoice[] {
  return speechSupported() ? window.speechSynthesis.getVoices() : [];
}

function useVoices(): SpeechSynthesisVoice[] {
  const [voices, setVoices] = useState(readVoices);
  useEffect(() => {
    if (!speechSupported()) {
      return undefined;
    }
    const update = (): void => {
      setVoices(readVoices());
    };
    window.speechSynthesis.addEventListener('voiceschanged', update);
    return () => {
      window.speechSynthesis.removeEventListener('voiceschanged', update);
    };
  }, []);
  return voices;
}

function useSpeaker(
  frame: RefObject<HTMLIFrameElement | null>,
  live: RefObject<Live>,
  onIdle: () => void,
  onFailed: () => void,
): () => Speaker | null {
  const speaker = useRef<Speaker | null>(null);
  useEffect(
    () => () => {
      speaker.current?.stop();
    },
    [],
  );
  return useCallback(() => {
    if (speaker.current === null && (speechSupported() || live.current.natural !== null)) {
      speaker.current = createSpeaker({
        frame: () => frame.current,
        settings: () => live.current,
        onFinished: () => {
          if (live.current.hasNext) {
            live.current.onNextChapter();
          } else {
            onIdle();
          }
        },
        onFailed,
      });
    }
    return speaker.current;
  }, [frame, live, onIdle, onFailed]);
}

interface VoiceChoice {
  voiceUri: string;
  setVoiceUri: (uri: string) => void;
  voices: SpeechSynthesisVoice[];
  naturalVoices: ReaderVoice[];
  defaultNatural: ReaderVoice | null;
  device: SpeechSynthesisVoice | null;
  natural: string | null;
}

function useVoiceChoice(): VoiceChoice {
  const [voiceUri, setVoiceUri] = usePreference<string>('tts.voice', '');
  const voices = useVoices();
  const natural = useReaderVoices().data;
  const naturalVoices = natural?.voices ?? [];
  return {
    voiceUri,
    setVoiceUri,
    voices,
    naturalVoices,
    defaultNatural: naturalVoices.find((voice) => voice.key === natural?.defaultVoice) ?? null,
    device: voices.find((item) => item.voiceURI === voiceUri) ?? null,
    natural: naturalKey(voiceUri, natural),
  };
}

export function useReadAloud({
  frame,
  loads,
  hasNext,
  onNextChapter,
}: ReadAloudOptions): ReadAloud {
  const [status, setStatus] = useState<SpeechStatus>('idle');
  const [rate, setRate] = usePreference<number>('tts.rate', 1, isRate);
  const [failed, setFailed] = useState(false);
  const { device, natural: naturalVoice, ...choice } = useVoiceChoice();
  const live = useRef<Live>({ rate, voice: null, natural: null, hasNext, onNextChapter, status });
  useEffect(() => {
    live.current = {
      rate,
      voice: device,
      natural: naturalVoice,
      hasNext,
      onNextChapter,
      status,
    };
  });
  const idle = useCallback(() => {
    setStatus('idle');
  }, []);
  const fail = useCallback(() => {
    setStatus('idle');
    setFailed(true);
  }, []);
  const speaker = useSpeaker(frame, live, idle, fail);
  useEffect(() => {
    speaker()?.reset();
    if (live.current.status === 'playing') {
      speaker()?.start(false);
    }
  }, [speaker, loads]);
  useEffect(() => {
    if (live.current.status === 'playing') {
      speaker()?.restart();
    }
  }, [speaker, rate, choice.voiceUri, naturalVoice]);
  const play = useCallback(() => {
    const engine = speaker();
    if (engine === null) {
      return;
    }
    setFailed(false);
    if (live.current.status === 'paused') {
      engine.resume();
      setStatus('playing');
    } else if (engine.start(true)) {
      setStatus('playing');
    }
  }, [speaker]);
  const pause = useCallback(() => {
    speaker()?.pause();
    setStatus('paused');
  }, [speaker]);
  const stop = useCallback(() => {
    speaker()?.stop();
    setStatus('idle');
  }, [speaker]);
  return {
    status,
    rate,
    setRate,
    ...choice,
    failed,
    play,
    pause,
    stop,
  };
}
