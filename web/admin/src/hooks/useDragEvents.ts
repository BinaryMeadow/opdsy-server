import type { RefObject } from 'react';
import { useEffect, useRef } from 'react';

type DragType = 'dragstart' | 'dragover' | 'dragleave' | 'dragend' | 'drop';

export type DragHandlers = Partial<Record<DragType, (event: DragEvent) => void>>;

export function useDragEvents(target: RefObject<HTMLElement | null>, handlers: DragHandlers): void {
  const latest = useRef(handlers);
  useEffect(() => {
    latest.current = handlers;
  });
  useEffect(() => {
    const element = target.current;
    if (element === null) {
      return;
    }
    const types: DragType[] = ['dragstart', 'dragover', 'dragleave', 'dragend', 'drop'];
    const listeners = types.map((type) => {
      const listener = (event: DragEvent): void => {
        latest.current[type]?.(event);
      };
      element.addEventListener(type, listener);
      return () => {
        element.removeEventListener(type, listener);
      };
    });
    return () => {
      for (const remove of listeners) {
        remove();
      }
    };
  }, [target]);
}
