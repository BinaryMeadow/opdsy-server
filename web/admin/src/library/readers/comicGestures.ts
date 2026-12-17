import type { RefObject } from 'react';
import { useCallback, useEffect, useState } from 'react';

export function useSwipe(
  target: RefObject<HTMLElement | null>,
  onMove: (dx: number, dy: number) => void,
): void {
  useEffect(() => {
    const element = target.current;
    if (element === null) {
      return undefined;
    }
    let start: { x: number; y: number } | null = null;
    const down = (event: TouchEvent): void => {
      const touch = event.touches[0];
      start =
        touch === undefined || event.touches.length > 1
          ? null
          : { x: touch.clientX, y: touch.clientY };
    };
    const up = (event: TouchEvent): void => {
      const touch = event.changedTouches[0];
      if (start !== null && touch !== undefined) {
        onMove(touch.clientX - start.x, touch.clientY - start.y);
      }
      start = null;
    };
    element.addEventListener('touchstart', down, { passive: true });
    element.addEventListener('touchend', up, { passive: true });
    return () => {
      element.removeEventListener('touchstart', down);
      element.removeEventListener('touchend', up);
    };
  }, [target, onMove]);
}

function useCentreTap(target: RefObject<HTMLElement | null>, onTap: () => void): void {
  useEffect(() => {
    const element = target.current;
    if (element === null) {
      return undefined;
    }
    const click = (event: MouseEvent): void => {
      if (event.button !== 0 || (window.getSelection()?.toString() ?? '') !== '') {
        return;
      }
      onTap();
    };
    element.addEventListener('click', click);
    return () => {
      element.removeEventListener('click', click);
    };
  }, [target, onTap]);
}

interface CleanView {
  clean: boolean;
  setClean: (clean: boolean) => void;
}

export function useCleanView(stage: RefObject<HTMLElement | null>): CleanView {
  const [clean, setClean] = useState(false);
  const toggle = useCallback(() => {
    setClean((value) => !value);
  }, []);
  useCentreTap(stage, toggle);
  useEffect(() => {
    if (!clean) {
      return undefined;
    }
    const active = document.activeElement;
    if (active instanceof HTMLElement && active.closest('[inert]') !== null) {
      active.blur();
    }
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        setClean(false);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
    };
  }, [clean]);
  return { clean, setClean };
}
