import type { RefObject } from 'react';
import { useEffect } from 'react';

export function useDismiss(
  open: boolean,
  close: (refocus: boolean) => void,
  container: RefObject<HTMLElement | null>,
): void {
  useEffect(() => {
    if (!open) {
      return undefined;
    }
    const onPointer = (event: PointerEvent): void => {
      if (!(event.target instanceof Node) || container.current?.contains(event.target) !== true) {
        close(false);
      }
    };
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        close(true);
      }
    };
    document.addEventListener('pointerdown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('pointerdown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open, close, container]);
}
