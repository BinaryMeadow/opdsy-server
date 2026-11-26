import type { ReactNode, RefObject } from 'react';
import { useEffect, useRef, useState } from 'react';
import type { BackdropArea } from '../store/preferences';
import { useBackdrop } from '../store/preferences';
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

function Layer({ src, preview }: { src: string; preview: string | null }): ReactNode {
  const ref = useRef<HTMLDivElement>(null);
  const [loaded, setLoaded] = useState<readonly string[]>([]);
  useParallax(ref, src);
  const markLoaded = (url: string): void => {
    setLoaded((current) => [...current, url]);
  };
  const fullLoaded = loaded.includes(src);
  return (
    <div
      ref={ref}
      className={styles.backdrop}
      data-loaded={fullLoaded || (preview !== null && loaded.includes(preview))}
      data-testid="backdrop"
      aria-hidden="true"
    >
      <div className={styles.layer}>
        {preview === null || fullLoaded ? null : (
          <img
            src={preview}
            alt=""
            decoding="async"
            onLoad={() => {
              markLoaded(preview);
            }}
          />
        )}
        <img
          className={styles.full}
          src={src}
          alt=""
          decoding="async"
          data-ready={fullLoaded}
          onLoad={() => {
            markLoaded(src);
          }}
        />
      </div>
    </div>
  );
}

export function Backdrop({
  area,
  src,
  preview = null,
}: {
  area: BackdropArea;
  src: string | null;
  preview?: string | null;
}): ReactNode {
  const enabled = useBackdrop(area);
  return enabled && src !== null ? <Layer key={src} src={src} preview={preview} /> : null;
}

const THUMBNAIL = /\/images\/thumbnail-\d+(?=\?|$)/;

function RandomPick({
  area,
  choices,
}: {
  area: BackdropArea;
  choices: readonly string[];
}): ReactNode {
  const [pick] = useState(() => choices[Math.floor(Math.random() * choices.length)] ?? null);
  const full = pick?.replace(THUMBNAIL, '/images/cover') ?? null;
  return <Backdrop area={area} src={full} preview={full === pick ? null : pick} />;
}

export function RandomBackdrop({
  area,
  covers,
}: {
  area: BackdropArea;
  covers: readonly (string | null)[];
}): ReactNode {
  const choices = covers.filter((cover): cover is string => cover !== null);
  return choices.length === 0 ? null : (
    <RandomPick key={choices.join('|')} area={area} choices={choices} />
  );
}
