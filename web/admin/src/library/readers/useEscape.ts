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
