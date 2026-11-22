import type { ReactNode, RefObject } from 'react';
import { useEffect, useRef, useState } from 'react';
import { usePreferences } from '../store/preferences';
import styles from './Backdrop.module.css';

const DRIFT = 0.4;

function useParallax(ref: RefObject<HTMLDivElement | null>, key: string): void {
  useEffect(() => {
    const element = ref.current;
    if (element === null) {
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
  }, [ref, key]);
}

function Layer({ src }: { src: string }): ReactNode {
  const ref = useRef<HTMLDivElement>(null);
  const [loadedSrc, setLoadedSrc] = useState<string | null>(null);
  useParallax(ref, src);
  return (
    <div
      ref={ref}
      className={styles.backdrop}
      data-loaded={loadedSrc === src}
      data-testid="backdrop"
      aria-hidden="true"
    >
      <div className={styles.layer}>
        <img
          src={src}
          alt=""
          decoding="async"
          onLoad={() => {
            setLoadedSrc(src);
          }}
        />
      </div>
    </div>
  );
}

export function Backdrop({ src }: { src: string | null }): ReactNode {
  const enabled = usePreferences((state) => state.parallax);
  return enabled && src !== null ? <Layer src={src} /> : null;
}

function RandomPick({ choices }: { choices: readonly string[] }): ReactNode {
  const [src] = useState(() => choices[Math.floor(Math.random() * choices.length)] ?? null);
  return <Backdrop src={src} />;
}

export function RandomBackdrop({ covers }: { covers: readonly (string | null)[] }): ReactNode {
  const choices = covers.filter((cover): cover is string => cover !== null);
  return choices.length === 0 ? null : <RandomPick key={choices.join('|')} choices={choices} />;
}
