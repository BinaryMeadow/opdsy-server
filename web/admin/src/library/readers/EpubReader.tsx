import type { ReactNode } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { EpubPoint, ProgressionDocument } from '../progression';
import { epubPoint, epubPosition } from '../progression';
import type { WebEpub } from '../types';
import type { EpubTheme } from './epubFrame';
import {
  readerCss,
  resourceHref,
  resourceUrl,
  scrollFraction,
  spineIndex,
  themeColours,
} from './epubFrame';
import { EpubControls, EpubFooter } from './EpubControls';
import { EpubToc } from './EpubToc';
import styles from './reader.module.css';
import { ReaderShell } from './ReaderShell';
import { usePreference } from './usePreference';
import { useProgressionSaver } from './useProgressionSaver';

interface EpubReaderProps {
  publicationId: number;
  title: string;
  book: WebEpub;
  initial: ProgressionDocument | null;
}

const STYLE_ID = 'opdsy-reader-style';

function defaultTheme(): EpubTheme {
  return document.documentElement.dataset.theme === 'light' ? 'light' : 'dark';
}

function chapterKey(event: KeyboardEvent, rtl: boolean): number {
  if (event.altKey || event.ctrlKey || event.metaKey || event.target instanceof HTMLInputElement) {
    return 0;
  }
  if (event.key === 'ArrowRight') {
    return rtl ? -1 : 1;
  }
  if (event.key === 'ArrowLeft') {
    return rtl ? 1 : -1;
  }
  return 0;
}

function scrollToFraction(scroller: Element, fraction: number): void {
  scroller.scrollTop = fraction * (scroller.scrollHeight - scroller.clientHeight);
}

function applyStyle(frame: HTMLIFrameElement, theme: EpubTheme, fontSize: number): void {
  const doc = frame.contentDocument;
  if (doc === null) {
    return;
  }
  let style = doc.getElementById(STYLE_ID);
  if (style === null) {
    style = doc.createElement('style');
    style.id = STYLE_ID;
    (doc.querySelector('head') ?? doc.documentElement).append(style);
  }
  style.textContent = readerCss(themeColours(theme), fontSize);
}

interface Target {
  index: number;
  fragment: string | null;
  fraction: number;
}

interface FrameWiring {
  element: HTMLIFrameElement;
  publicationId: number;
  spine: WebEpub['spine'];
  target: Target;
  setPoint: (point: EpubPoint) => void;
  onKey: (event: KeyboardEvent) => void;
}

function wireFrame({ element, publicationId, spine, target, setPoint, onKey }: FrameWiring): void {
  const win = element.contentWindow;
  const doc = element.contentDocument;
  if (win === null || doc === null) {
    return;
  }
  const loaded = resourceHref(publicationId, win.location.href);
  const index = loaded === null ? -1 : spineIndex(spine, loaded);
  const current = index >= 0 ? index : target.index;
  const scroller = doc.scrollingElement ?? doc.documentElement;
  if (index >= 0 && index !== target.index) {
    setPoint({ index, fraction: 0 });
  } else if (target.fragment === null) {
    scrollToFraction(scroller, target.fraction);
  }
  win.addEventListener(
    'scroll',
    () => {
      setPoint({ index: current, fraction: scrollFraction(scroller) });
    },
    { passive: true },
  );
  doc.addEventListener('click', (event) => {
    const anchor = event.target instanceof Element ? event.target.closest('a[href]') : null;
    const link = anchor?.getAttribute('href') ?? null;
    if (link === null) {
      return;
    }
    const url = new URL(link, win.location.href);
    if (url.origin !== window.location.origin) {
      event.preventDefault();
      window.open(url.href, '_blank', 'noopener,noreferrer');
    }
  });
  doc.addEventListener('keydown', onKey);
}

function useChapterKeys(
  rtl: boolean,
  step: (delta: number) => void,
): (event: KeyboardEvent) => void {
  const onKeyRef = useRef<(event: KeyboardEvent) => void>(() => undefined);
  useEffect(() => {
    onKeyRef.current = (event: KeyboardEvent): void => {
      const delta = chapterKey(event, rtl);
      if (delta !== 0) {
        event.preventDefault();
        step(delta);
      }
    };
  }, [rtl, step]);
  const listener = useCallback((event: KeyboardEvent): void => {
    onKeyRef.current(event);
  }, []);
  useEffect(() => {
    window.addEventListener('keydown', listener);
    return () => {
      window.removeEventListener('keydown', listener);
    };
  }, [listener]);
  return listener;
}

function useEpubState(spine: WebEpub['spine'], initial: ProgressionDocument | null) {
  const [point, setPoint] = useState<EpubPoint>(() => epubPoint(initial, spine));
  const [target, setTarget] = useState<Target>(() => ({
    index: point.index,
    fragment: null,
    fraction: point.fraction,
  }));
  const [theme, setTheme] = usePreference<EpubTheme>('epub.theme', defaultTheme());
  const [fontSize, setFontSize] = usePreference<number>('epub.fontSize', 110);
  const [tocOpen, setTocOpen] = useState(false);
  const frame = useRef<HTMLIFrameElement>(null);
  return {
    point,
    setPoint,
    target,
    setTarget,
    theme,
    setTheme,
    fontSize,
    setFontSize,
    tocOpen,
    setTocOpen,
    frame,
  };
}

function useEpubReader({ publicationId, book, initial }: EpubReaderProps) {
  const spine = book.spine;
  const state = useEpubState(spine, initial);
  const { point, setPoint, setTarget, theme, fontSize, frame } = state;
  const save = useProgressionSaver(publicationId);
  const open = useCallback(
    (index: number, fragment: string | null = null, fraction = 0) => {
      setTarget({ index, fragment, fraction });
      setPoint({ index, fraction });
    },
    [setPoint, setTarget],
  );
  const step = useCallback(
    (delta: number) => {
      const index = point.index + delta;
      if (index >= 0 && index < spine.length) {
        open(index, null, delta < 0 ? 1 : 0);
      }
    },
    [open, point.index, spine.length],
  );
  useEffect(() => {
    save(epubPosition(point, spine));
  }, [save, point, spine]);
  useEffect(() => {
    if (frame.current !== null) {
      applyStyle(frame.current, theme, fontSize);
    }
  }, [frame, theme, fontSize]);
  const onKey = useChapterKeys(book.direction === 'rtl', step);
  return { ...state, spine, open, step, onKey };
}

export function EpubReader(props: EpubReaderProps): ReactNode {
  const { publicationId, title, book } = props;
  const { t } = useTranslation();
  const reader = useEpubReader(props);
  const { spine, point, target, theme, fontSize, tocOpen, setTocOpen, frame } = reader;
  const href = spine[target.index]?.href ?? '';
  const source = resourceUrl(
    publicationId,
    target.fragment === null ? href : `${href}#${target.fragment}`,
  );
  const onLoad = (): void => {
    if (frame.current !== null) {
      applyStyle(frame.current, theme, fontSize);
      wireFrame({
        element: frame.current,
        publicationId,
        spine,
        target,
        setPoint: reader.setPoint,
        onKey: reader.onKey,
      });
    }
  };

  return (
    <ReaderShell
      publicationId={publicationId}
      title={title}
      progress={epubPosition(point, spine).progression}
      controls={
        <EpubControls
          theme={theme}
          fontSize={fontSize}
          tocOpen={tocOpen}
          onTheme={reader.setTheme}
          onFontSize={reader.setFontSize}
          onToggleToc={() => {
            setTocOpen(!tocOpen);
          }}
        />
      }
      tone={theme}
    >
      <div className={styles.epub}>
        {tocOpen ? (
          <EpubToc
            book={book}
            current={point.index}
            onChoose={(index, fragment) => {
              reader.open(index, fragment);
              setTocOpen(false);
            }}
            onClose={() => {
              setTocOpen(false);
            }}
          />
        ) : null}
        <iframe
          ref={frame}
          key={source}
          className={styles.epubFrame}
          src={source}
          sandbox="allow-same-origin"
          title={t('library.reader.chapterTitle', {
            title,
            chapter: point.index + 1,
            count: spine.length,
          })}
          onLoad={onLoad}
        />
      </div>
      <EpubFooter
        chapter={point.index}
        count={spine.length}
        rtl={book.direction === 'rtl'}
        onStep={reader.step}
      />
    </ReaderShell>
  );
}
