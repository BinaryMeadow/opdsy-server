import type { RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';

export interface RailState {
  ref: RefObject<HTMLDivElement | null>;
  canBack: boolean;
  canForward: boolean;
  scroll: (direction: 1 | -1) => void;
}

function sign(element: HTMLElement): number {
  return getComputedStyle(element).direction === 'rtl' ? -1 : 1;
}

export function useRail(count: number): RailState {
  const ref = useRef<HTMLDivElement>(null);
  const [edges, setEdges] = useState({ canBack: false, canForward: false });

  useEffect(() => {
    const rail = ref.current;
    if (rail === null) {
      return;
    }
    const measure = (): void => {
      const offset = Math.abs(rail.scrollLeft);
      const end = rail.scrollWidth - rail.clientWidth;
      setEdges({ canBack: offset > 1, canForward: offset < end - 1 });
    };
    measure();
    rail.addEventListener('scroll', measure, { passive: true });
    const observer = new ResizeObserver(measure);
    observer.observe(rail);
    return () => {
      rail.removeEventListener('scroll', measure);
      observer.disconnect();
    };
  }, [count]);

  const scroll = useCallback((direction: 1 | -1) => {
    const rail = ref.current;
    if (rail === null) {
      return;
    }
    const smooth = !matchMedia('(prefers-reduced-motion: reduce)').matches;
    rail.scrollBy({
      left: direction * sign(rail) * rail.clientWidth * 0.9,
      behavior: smooth ? 'smooth' : 'auto',
    });
  }, []);

  return { ref, ...edges, scroll };
}
