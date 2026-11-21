import type { ReactNode } from 'react';
import { useEffect, useRef, useState } from 'react';
import styles from './book.module.css';

const DRIFT = 0.4;

export function Backdrop({ src }: { src: string | null }): ReactNode {
  const ref = useRef<HTMLDivElement>(null);
  const [loadedSrc, setLoadedSrc] = useState<string | null>(null);

  useEffect(() => {
    const element = ref.current;
    if (element === null || src === null) {
      return undefined;
    }
    let frame = 0;
    const update = (): void => {
      frame = 0;
      const height = element.offsetHeight || 1;
      const scrolled = Math.max(window.scrollY, 0);
      element.style.setProperty('--backdrop-shift', `${String(scrolled * DRIFT)}px`);
      element.style.setProperty('--backdrop-fade', String(Math.max(0, 1 - scrolled / height)));
    };
    const onScroll = (): void => {
      if (frame === 0) {
        frame = requestAnimationFrame(update);
      }
    };
    update();
    window.addEventListener('scroll', onScroll, { passive: true });
    return () => {
      window.removeEventListener('scroll', onScroll);
      if (frame !== 0) {
        cancelAnimationFrame(frame);
      }
    };
  }, [src]);

  if (src === null) {
    return null;
  }
  return (
    <div ref={ref} className={styles.backdrop} data-loaded={loadedSrc === src} aria-hidden="true">
      <img
        src={src}
        alt=""
        decoding="async"
        onLoad={() => {
          setLoadedSrc(src);
        }}
      />
    </div>
  );
}
