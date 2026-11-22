import { useCallback, useEffect, useRef } from 'react';

const PROPERTY = '--account-block-end';

export function useAccountInset(): (element: HTMLDivElement | null) => void {
  const observer = useRef<ResizeObserver | null>(null);
  const release = useCallback(() => {
    observer.current?.disconnect();
    observer.current = null;
    document.documentElement.style.removeProperty(PROPERTY);
  }, []);
  useEffect(() => release, [release]);
  return useCallback(
    (element: HTMLDivElement | null) => {
      release();
      if (element === null) {
        return;
      }
      const root = document.documentElement;
      const next = new ResizeObserver(() => {
        root.style.setProperty(
          PROPERTY,
          `${String(Math.ceil(element.getBoundingClientRect().bottom))}px`,
        );
      });
      next.observe(element);
      observer.current = next;
    },
    [release],
  );
}
