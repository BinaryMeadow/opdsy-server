import type { RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useAnnotations, useDeleteAnnotation, useSaveAnnotation } from '../annotations/api';
import { cfiSpine, cfiToRange, rangeToCfi } from '../annotations/cfi';
import type { PaintedHighlight } from '../annotations/highlights';
import { caretAt, highlightAt, paintHighlights } from '../annotations/highlights';
import type { WebAnnotation } from '../annotations/model';
import { createAnnotation, createBookmark } from '../annotations/model';
import type { Anchored } from './useReaderSelection';

interface Options {
  publicationId: number;
  identifier: string;
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
  chapter: number;
  href: string;
  progression: number;
  open: (index: number) => void;
}

const SNIPPET_LENGTH = 80;
const PROBE_INSET = 24;

function rangeTop(range: Range): number {
  const rect = range.getBoundingClientRect();
  if (rect.top !== 0 || rect.height !== 0 || !range.collapsed) {
    return rect.top;
  }
  const node = range.startContainer;
  const element = node instanceof Element ? node : node.parentElement;
  return element?.getBoundingClientRect().top ?? 0;
}

function scrollToCfi(frame: HTMLIFrameElement | null, annotation: WebAnnotation): boolean {
  const doc = frame?.contentDocument ?? null;
  const location = doc === null ? null : cfiToRange(doc, annotation.cfi);
  if (doc === null || location === null) {
    return false;
  }
  const scroller = doc.scrollingElement ?? doc.documentElement;
  const offset = annotation.kind === 'bookmark' ? 0 : scroller.clientHeight / 3;
  scroller.scrollTop += rangeTop(location.range) - offset;
  return true;
}

function visibleCaret(doc: Document): Range | null {
  const scroller = doc.scrollingElement ?? doc.documentElement;
  for (let y = PROBE_INSET; y < scroller.clientHeight; y += PROBE_INSET) {
    const caret = caretAt(doc, PROBE_INSET, y);
    if (caret !== null && caret.node.nodeType === Node.TEXT_NODE) {
      const range = doc.createRange();
      range.setStart(caret.node, caret.offset);
      range.collapse(true);
      return range;
    }
  }
  return null;
}

function snippet(range: Range): string {
  const text = range.startContainer.textContent ?? '';
  const words = text.slice(range.startOffset).replace(/\s+/g, ' ').trim();
  return words.length > SNIPPET_LENGTH ? `${words.slice(0, SNIPPET_LENGTH).trimEnd()}...` : words;
}

function bookmarkOnScreen(
  frame: HTMLIFrameElement | null,
  chapter: number,
  bookmarks: readonly WebAnnotation[],
): WebAnnotation | null {
  const doc = frame?.contentDocument ?? null;
  if (doc === null) {
    return null;
  }
  const height = (doc.scrollingElement ?? doc.documentElement).clientHeight;
  return (
    bookmarks.find((bookmark) => {
      if (cfiSpine(bookmark.cfi) !== chapter) {
        return false;
      }
      const location = cfiToRange(doc, bookmark.cfi);
      if (location === null) {
        return false;
      }
      const top = rangeTop(location.range);
      return top >= -PROBE_INSET && top < height;
    }) ?? null
  );
}

function useHighlightClicks(
  frame: RefObject<HTMLIFrameElement | null>,
  loads: number,
  painted: RefObject<PaintedHighlight[]>,
  onHit: (annotation: WebAnnotation) => void,
): void {
  useEffect(() => {
    const doc = frame.current?.contentDocument ?? null;
    if (doc === null) {
      return undefined;
    }
    const onClick = (event: MouseEvent): void => {
      if (doc.getSelection()?.isCollapsed === false) {
        return;
      }
      const hit = highlightAt(doc, painted.current, event.clientX, event.clientY);
      if (hit !== null) {
        onHit(hit);
      }
    };
    doc.addEventListener('click', onClick);
    return () => {
      doc.removeEventListener('click', onClick);
    };
  }, [frame, loads, painted, onHit]);
}

interface EpubAnnotations {
  annotations: WebAnnotation[];
  editing: WebAnnotation | null;
  setEditing: (annotation: WebAnnotation | null) => void;
  listOpen: boolean;
  setListOpen: (open: boolean) => void;
  create: (selected: Anchored) => void;
  update: (annotation: WebAnnotation) => void;
  destroy: (annotation: WebAnnotation) => void;
  jump: (annotation: WebAnnotation) => void;
  bookmarked: boolean;
  toggleBookmark: () => void;
}

export function useEpubAnnotations(options: Options): EpubAnnotations {
  const { publicationId, identifier, frame, loads, chapter, href, progression, open } = options;
  const list = useAnnotations(publicationId);
  const save = useSaveAnnotation(publicationId);
  const remove = useDeleteAnnotation(publicationId);
  const [editing, setEditing] = useState<WebAnnotation | null>(null);
  const [listOpen, setListOpen] = useState(false);
  const painted = useRef<PaintedHighlight[]>([]);
  const pending = useRef<WebAnnotation | null>(null);
  const data = list.data?.filter((item) => item.page === null);
  const [bookmark, setBookmark] = useState<WebAnnotation | null>(null);
  useEffect(() => {
    const bookmarks = (data ?? []).filter((item) => item.kind === 'bookmark');
    const request = requestAnimationFrame(() => {
      setBookmark(bookmarkOnScreen(frame.current, chapter, bookmarks));
    });
    return () => {
      cancelAnimationFrame(request);
    };
  }, [frame, loads, chapter, data, progression]);
  useEffect(() => {
    const element = frame.current;
    if (element === null) {
      return;
    }
    painted.current = paintHighlights(element, chapter, data ?? []);
    if (pending.current !== null && scrollToCfi(element, pending.current)) {
      pending.current = null;
    }
  }, [frame, loads, chapter, data]);
  useHighlightClicks(frame, loads, painted, setEditing);
  const create = useCallback(
    (selected: Anchored) => {
      const cfi = rangeToCfi(selected.range, chapter);
      const annotation = createAnnotation(
        { scope: identifier, source: href, cfi, text: selected.text, progression },
        'yellow',
      );
      save.mutate(annotation);
      setEditing(annotation);
    },
    [chapter, identifier, href, progression, save],
  );
  const update = useCallback(
    (annotation: WebAnnotation) => {
      const next = { ...annotation, modified: new Date().toISOString() };
      save.mutate(next);
      setEditing(next);
    },
    [save],
  );
  const destroy = useCallback(
    (annotation: WebAnnotation) => {
      remove.mutate(annotation.id);
      setEditing(null);
    },
    [remove],
  );
  const toggleBookmark = (): void => {
    if (bookmark !== null) {
      remove.mutate(bookmark.id);
      setBookmark(null);
      return;
    }
    const doc = frame.current?.contentDocument ?? null;
    const range = doc === null ? null : visibleCaret(doc);
    if (range === null) {
      return;
    }
    const created = createBookmark({
      scope: identifier,
      source: href,
      cfi: rangeToCfi(range, chapter),
      text: snippet(range),
      progression,
    });
    save.mutate(created);
    setBookmark(created);
  };
  const jump = (annotation: WebAnnotation): void => {
    const spine = cfiSpine(annotation.cfi);
    setListOpen(false);
    if (spine === chapter) {
      scrollToCfi(frame.current, annotation);
    } else if (spine !== null) {
      pending.current = annotation;
      open(spine);
    }
  };
  return {
    annotations: data ?? [],
    editing,
    setEditing,
    listOpen,
    setListOpen,
    create,
    update,
    destroy,
    jump,
    bookmarked: bookmark !== null,
    toggleBookmark,
  };
}
