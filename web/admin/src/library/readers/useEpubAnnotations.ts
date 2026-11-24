import type { RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useAnnotations, useDeleteAnnotation, useSaveAnnotation } from '../annotations/api';
import { cfiSpine, cfiToRange, rangeToCfi } from '../annotations/cfi';
import type { PaintedHighlight } from '../annotations/highlights';
import { highlightAt, paintHighlights } from '../annotations/highlights';
import type { WebAnnotation } from '../annotations/model';
import { createAnnotation } from '../annotations/model';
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

function scrollToCfi(frame: HTMLIFrameElement | null, cfi: string): boolean {
  const doc = frame?.contentDocument ?? null;
  const location = doc === null ? null : cfiToRange(doc, cfi);
  if (doc === null || location === null) {
    return false;
  }
  const scroller = doc.scrollingElement ?? doc.documentElement;
  const rect = location.range.getBoundingClientRect();
  scroller.scrollTop += rect.top - scroller.clientHeight / 3;
  return true;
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
}

export function useEpubAnnotations(options: Options): EpubAnnotations {
  const { publicationId, identifier, frame, loads, chapter, href, progression, open } = options;
  const list = useAnnotations(publicationId);
  const save = useSaveAnnotation(publicationId);
  const remove = useDeleteAnnotation(publicationId);
  const [editing, setEditing] = useState<WebAnnotation | null>(null);
  const [listOpen, setListOpen] = useState(false);
  const painted = useRef<PaintedHighlight[]>([]);
  const pending = useRef<string | null>(null);
  const data = list.data;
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
  const jump = (annotation: WebAnnotation): void => {
    const spine = cfiSpine(annotation.cfi);
    setListOpen(false);
    if (spine === chapter) {
      scrollToCfi(frame.current, annotation.cfi);
    } else if (spine !== null) {
      pending.current = annotation.cfi;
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
  };
}
