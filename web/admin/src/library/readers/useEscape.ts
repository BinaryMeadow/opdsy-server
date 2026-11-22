import type { RefObject } from 'react';
import { useEffect } from 'react';

export function useEscape(onEscape: () => void, onMount?: () => void): void {
  useEffect(() => {
    onMount?.();
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        onEscape();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
    };
  }, [onEscape, onMount]);
}

export function useReturnFocus(fallback?: RefObject<HTMLElement | null>): void {
  useEffect(() => {
    const active = document.activeElement;
    const opener = active instanceof HTMLElement && active !== document.body ? active : null;
    const backup = fallback?.current ?? null;
    return () => {
      const destination = opener?.isConnected === true ? opener : backup;
      destination?.focus();
    };
  }, [fallback]);
}
