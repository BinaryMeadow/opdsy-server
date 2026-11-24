import type { ReactNode } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { EpubPoint, ProgressionDocument } from '../progression';
import { epubPoint, epubPosition } from '../progression';
import type { WebEpub } from '../types';
import type { EpubTheme } from './epubFrame';
import {
  EPUB_THEMES,
  applyStyle,
  resourceHref,
  resourceUrl,
  scrollFraction,
  spineIndex,
} from './epubFrame';
import { EpubControls, EpubFooter } from './EpubControls';
import { ChapterError, useChapterLoad } from './ChapterError';
import { DefineLayer } from './DefineLayer';
import { EpubToc } from './EpubToc';
import { ReadAloudBar } from './ReadAloudBar';
import { useChapterKeys } from './epubKeys';
import { isElement, linkAction } from './readerEvents';
import { AnnotationEditor, AnnotationList } from '../annotations/AnnotationPanels';
import { useEpubAnnotations } from './useEpubAnnotations';
import styles from './reader.module.css';
import { ReaderShell } from './ReaderShell';
import { oneOf, usePreference } from './usePreference';
import { useProgressionSaver } from './useProgressionSaver';

interface EpubReaderProps {
  publicationId: number;
  title: string;
  identifier: string;
  book: WebEpub;
  initial: ProgressionDocument | null;
}

function defaultTheme(): EpubTheme {
  return document.documentElement.dataset.theme === 'light' ? 'light' : 'dark';
}

function isFontSize(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value) && value >= 70 && value <= 220;
}

function scrollToFraction(scroller: Element, fraction: number): void {
  scroller.scrollTop = fraction * (scroller.scrollHeight - scroller.clientHeight);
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
    const anchor = isElement(event.target) ? event.target.closest('a[href]') : null;
    const link = anchor?.getAttribute('href') ?? null;
    if (link === null) {
      return;
    }
    const action = linkAction(link, win.location.href, window.location.origin);
    if (action.kind === 'follow') {
      return;
    }
    event.preventDefault();
    if (action.kind === 'open') {
      window.open(action.href, '_blank', 'noopener,noreferrer');
    }
  });
  doc.addEventListener('keydown', onKey);
}

function useEpubState(spine: WebEpub['spine'], initial: ProgressionDocument | null) {
  const [point, setPoint] = useState<EpubPoint>(() => epubPoint(initial, spine));
  const [target, setTarget] = useState<Target>(() => ({
    index: point.index,
    fragment: null,
    fraction: point.fraction,
  }));
  const [theme, setTheme] = usePreference<EpubTheme>(
    'epub.theme',
    defaultTheme(),
    oneOf(EPUB_THEMES),
  );
  const [fontSize, setFontSize] = usePreference<number>('epub.fontSize', 110, isFontSize);
  const [tocOpen, setTocOpen] = useState(false);
  const [speechOpen, setSpeechOpen] = useState(false);
  const [loads, setLoads] = useState(0);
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
    speechOpen,
    setSpeechOpen,
    loads,
    setLoads,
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
  const progress = epubPosition(point, spine).progression;
  const notes = useEpubAnnotations({
    publicationId,
    identifier: props.identifier,
    frame,
    loads: reader.loads,
    chapter: point.index,
    href,
    progression: progress,
    open: reader.open,
  });
  const source = resourceUrl(
    publicationId,
    target.fragment === null ? href : `${href}#${target.fragment}`,
  );
  const chapter = useChapterLoad(source);
  const onLoad = (): void => {
    if (frame.current !== null && chapter.loaded(frame.current)) {
      applyStyle(frame.current, theme, fontSize);
      wireFrame({
        element: frame.current,
        publicationId,
        spine,
        target,
        setPoint: reader.setPoint,
        onKey: reader.onKey,
      });
      reader.setLoads((count) => count + 1);
    }
  };

  return (
    <ReaderShell
      publicationId={publicationId}
      title={title}
      progress={progress}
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
          notesOpen={notes.listOpen}
          bookmarked={notes.bookmarked}
          onToggleBookmark={notes.toggleBookmark}
          onToggleNotes={() => {
            notes.setListOpen(!notes.listOpen);
          }}
          speechOpen={reader.speechOpen}
          onToggleSpeech={() => {
            reader.setSpeechOpen(!reader.speechOpen);
          }}
        />
      }
      tone={theme}
    >
      {reader.speechOpen ? (
        <ReadAloudBar
          frame={frame}
          loads={reader.loads}
          hasNext={point.index < spine.length - 1}
          onNextChapter={() => {
            reader.step(1);
          }}
        />
      ) : null}
      <div className={styles.epub}>
        <DefineLayer frame={frame} loads={reader.loads} onHighlight={notes.create} />
        {notes.listOpen ? (
          <AnnotationList
            annotations={notes.annotations}
            onChoose={notes.jump}
            onClose={() => {
              notes.setListOpen(false);
            }}
          />
        ) : null}
        {notes.editing === null ? null : (
          <AnnotationEditor
            key={notes.editing.id}
            annotation={notes.editing}
            onSave={notes.update}
            onDelete={notes.destroy}
            onClose={() => {
              notes.setEditing(null);
            }}
          />
        )}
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
        {chapter.failed ? <ChapterError onRetry={chapter.retry} /> : null}
        <iframe
          ref={frame}
          key={chapter.key}
          className={styles.epubFrame}
          src={source}
          sandbox="allow-same-origin allow-scripts"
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
