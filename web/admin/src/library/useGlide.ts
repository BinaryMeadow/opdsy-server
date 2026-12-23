import type { FocusEvent, PointerEvent, RefObject } from 'react';
import { useEffect, useRef } from 'react';
import styles from './bookActions.module.css';

/** Slides the dock highlight to whichever item is hovered or focused. */
export function useGlide(): {
  dock: RefObject<HTMLDivElement | null>;
  glide: RefObject<HTMLSpanElement | null>;
  handlers: {
    onPointerOver: (event: PointerEvent<HTMLDivElement>) => void;
    onPointerLeave: () => void;
    onFocus: (event: FocusEvent<HTMLDivElement>) => void;
    onBlur: (event: FocusEvent<HTMLDivElement>) => void;
  };
} {
  const dock = useRef<HTMLDivElement>(null);
  const glide = useRef<HTMLSpanElement>(null);
  const hide = (): void => {
    glide.current?.removeAttribute('data-visible');
  };
  useEffect(() => {
    const container = dock.current;
    if (container === null || typeof ResizeObserver === 'undefined') {
      return;
    }
    // A layout change leaves the highlight at stale coordinates, so drop it until the next hover or focus.
    const observer = new ResizeObserver(() => {
      glide.current?.removeAttribute('data-visible');
    });
    observer.observe(container);
    return () => {
      observer.disconnect();
    };
  }, []);
  const move = (target: EventTarget): void => {
    const indicator = glide.current;
    const container = dock.current;
    const item =
      target instanceof Element ? target.closest<HTMLElement>(`.${styles.item ?? ''}`) : null;
    const menu = item?.closest(`.${styles.adminItems ?? ''}`);
    if (
      indicator === null ||
      container === null ||
      item === null ||
      (menu instanceof HTMLElement && getComputedStyle(menu).display !== 'contents')
    ) {
      hide();
      return;
    }
    const box = container.getBoundingClientRect();
    const rect = item.getBoundingClientRect();
    const x = rect.left - box.left - container.clientLeft;
    const y = rect.top - box.top - container.clientTop;
    indicator.style.inlineSize = `${String(rect.width)}px`;
    indicator.style.blockSize = `${String(rect.height)}px`;
    indicator.style.transform = `translate(${String(x)}px, ${String(y)}px)`;
    indicator.setAttribute('data-visible', '');
  };
  return {
    dock,
    glide,
    handlers: {
      onPointerOver: (event) => {
        move(event.target);
      },
      onPointerLeave: () => {
        if (dock.current?.contains(document.activeElement) !== true) {
          hide();
        }
      },
      onFocus: (event) => {
        move(event.target);
      },
      onBlur: (event) => {
        if (
          !(event.nativeEvent.relatedTarget instanceof Node) ||
          !dock.current?.contains(event.nativeEvent.relatedTarget)
        ) {
          hide();
        }
      },
    },
  };
}
