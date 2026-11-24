import { useCallback, useEffect, useRef } from 'react';
import { isNavigationKeyIgnored } from './readerEvents';

function chapterKey(event: KeyboardEvent, rtl: boolean): number {
  if (isNavigationKeyIgnored(event)) {
    return 0;
  }
  if (event.key === 'ArrowRight') {
    return rtl ? -1 : 1;
  }
  if (event.key === 'ArrowLeft') {
    return rtl ? 1 : -1;
  }
  return 0;
}

export function useChapterKeys(
  rtl: boolean,
  step: (delta: number) => void,
): (event: KeyboardEvent) => void {
  const onKeyRef = useRef<(event: KeyboardEvent) => void>(() => undefined);
  useEffect(() => {
    onKeyRef.current = (event: KeyboardEvent): void => {
      const delta = chapterKey(event, rtl);
      if (delta !== 0) {
        event.preventDefault();
        step(delta);
      }
    };
  }, [rtl, step]);
  const listener = useCallback((event: KeyboardEvent): void => {
    onKeyRef.current(event);
  }, []);
  useEffect(() => {
    window.addEventListener('keydown', listener);
    return () => {
      window.removeEventListener('keydown', listener);
    };
  }, [listener]);
  return listener;
}
