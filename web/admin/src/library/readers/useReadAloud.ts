import type { RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Speaker, SpeakerSettings } from './speaker';
import { createSpeaker, speechSupported } from './speaker';
import { usePreference } from './usePreference';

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
  play: () => void;
  pause: () => void;
  stop: () => void;
}

interface Live extends SpeakerSettings {
  hasNext: boolean;
  onNextChapter: () => void;
  status: SpeechStatus;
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
): () => Speaker | null {
  const speaker = useRef<Speaker | null>(null);
  useEffect(
    () => () => {
      speaker.current?.stop();
    },
    [],
  );
  return useCallback(() => {
    if (speaker.current === null && speechSupported()) {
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
      });
    }
    return speaker.current;
  }, [frame, live, onIdle]);
}

export function useReadAloud({
  frame,
  loads,
  hasNext,
  onNextChapter,
}: ReadAloudOptions): ReadAloud {
  const [status, setStatus] = useState<SpeechStatus>('idle');
  const [rate, setRate] = usePreference<number>('tts.rate', 1);
  const [voiceUri, setVoiceUri] = usePreference<string>('tts.voice', '');
  const voices = useVoices();
  const live = useRef<Live>({ rate, voice: null, hasNext, onNextChapter, status });
  useEffect(() => {
    live.current = {
      rate,
      voice: voices.find((item) => item.voiceURI === voiceUri) ?? null,
      hasNext,
      onNextChapter,
      status,
    };
  });
  const idle = useCallback(() => {
    setStatus('idle');
  }, []);
  const speaker = useSpeaker(frame, live, idle);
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
  }, [speaker, rate, voiceUri]);
  const play = useCallback(() => {
    const engine = speaker();
    if (engine === null) {
      return;
    }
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
  return { status, rate, setRate, voiceUri, setVoiceUri, voices, play, pause, stop };
}
