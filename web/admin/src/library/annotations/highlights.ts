import { cfiToRange } from './cfi';
import type { WebAnnotation } from './model';
import { HIGHLIGHT_COLOURS } from './model';

interface HighlightWindow {
  CSS?: { highlights?: Map<string, unknown> };
  Highlight?: new (...ranges: Range[]) => unknown;
}

interface CaretDocument {
  caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null;
  caretRangeFromPoint?: (x: number, y: number) => Range | null;
}

interface CaretPoint {
  node: Node;
  offset: number;
}

export interface PaintedHighlight {
  annotation: WebAnnotation;
  range: Range;
}

function highlightName(colour: string): string {
  return `opdsy-hl-${colour}`;
}

export function highlightCss(): string[] {
  const tints: Record<string, string> = {
    yellow: 'rgba(250, 204, 21, 0.4)',
    green: 'rgba(74, 222, 128, 0.4)',
    blue: 'rgba(96, 165, 250, 0.4)',
    pink: 'rgba(244, 114, 182, 0.4)',
    orange: 'rgba(251, 146, 60, 0.4)',
  };
  return HIGHLIGHT_COLOURS.map(
    (colour) =>
      `::highlight(${highlightName(colour)}) { background-color: ${tints[colour] ?? ''}; color: inherit; }`,
  );
}

export function paintHighlights(
  frame: HTMLIFrameElement,
  spine: number,
  annotations: readonly WebAnnotation[],
): PaintedHighlight[] {
  const doc = frame.contentDocument;
  const win: (Window & HighlightWindow) | null = frame.contentWindow;
  if (doc === null || win === null || doc.URL === 'about:blank') {
    return [];
  }
  const painted = annotations.flatMap((annotation) => {
    if (annotation.kind !== 'highlight') {
      return [];
    }
    const location = cfiToRange(doc, annotation.cfi);
    return location?.spine === spine ? [{ annotation, range: location.range }] : [];
  });
  const registry = win.CSS?.highlights;
  const Highlight = win.Highlight;
  if (registry !== undefined && Highlight !== undefined) {
    for (const colour of HIGHLIGHT_COLOURS) {
      const ranges = painted
        .filter((item) => item.annotation.colour === colour)
        .map((item) => item.range);
      if (ranges.length === 0) {
        registry.delete(highlightName(colour));
      } else {
        registry.set(highlightName(colour), new Highlight(...ranges));
      }
    }
  }
  return painted;
}

export function caretAt(doc: Document, x: number, y: number): CaretPoint | null {
  const caret = doc as unknown as CaretDocument;
  const position = caret.caretPositionFromPoint?.(x, y) ?? null;
  if (position !== null) {
    return { node: position.offsetNode, offset: position.offset };
  }
  const range = caret.caretRangeFromPoint?.(x, y) ?? null;
  return range === null ? null : { node: range.startContainer, offset: range.startOffset };
}

export function highlightAt(
  doc: Document,
  painted: readonly PaintedHighlight[],
  x: number,
  y: number,
): WebAnnotation | null {
  const caret = caretAt(doc, x, y);
  if (caret === null) {
    return null;
  }
  const hit = painted.find(({ range }) => {
    try {
      return range.isPointInRange(caret.node, caret.offset);
    } catch {
      return false;
    }
  });
  return hit?.annotation ?? null;
}
