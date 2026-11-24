import type { RefObject } from 'react';
import { useEffect, useState } from 'react';
import type { SelectedText } from './selection';
import { extractSelection } from './selection';

const MAX_HIGHLIGHT = 4000;

export interface Anchored {
  x: number;
  y: number;
  above: boolean;
  range: Range;
  text: string;
  word: SelectedText | null;
}

function anchor(frame: HTMLIFrameElement): Anchored | null {
  const selection = frame.contentWindow?.getSelection() ?? null;
  if (selection === null || selection.isCollapsed || selection.rangeCount === 0) {
    return null;
  }
  const text = selection.toString();
  if (text.trim() === '' || text.length > MAX_HIGHLIGHT) {
    return null;
  }
  const range = selection.getRangeAt(0).cloneRange();
  const rect = range.getBoundingClientRect();
  const above = rect.bottom + 56 > frame.clientHeight;
  return {
    x: Math.min(
      frame.clientWidth - 110,
      Math.max(110, frame.offsetLeft + rect.left + rect.width / 2),
    ),
    y: frame.offsetTop + (above ? rect.top - 8 : rect.bottom + 8),
    above,
    range,
    text: text.trim(),
    word: extractSelection(text),
  };
}

export function useReaderSelection(
  frame: RefObject<HTMLIFrameElement | null>,
  loads: number,
): [Anchored | null, () => void] {
  const [selected, setSelected] = useState<Anchored | null>(null);
  useEffect(() => {
    const element = frame.current;
    const doc = element?.contentDocument ?? null;
    const win = element?.contentWindow ?? null;
    if (element === null || doc === null || win === null) {
      return undefined;
    }
    let timer = 0;
    const onSelection = (): void => {
      window.clearTimeout(timer);
      timer = window.setTimeout(() => {
        setSelected(anchor(element));
      }, 250);
    };
    const onScroll = (): void => {
      setSelected(null);
    };
    doc.addEventListener('selectionchange', onSelection);
    win.addEventListener('scroll', onScroll, { passive: true });
    return () => {
      window.clearTimeout(timer);
      doc.removeEventListener('selectionchange', onSelection);
      win.removeEventListener('scroll', onScroll);
    };
  }, [frame, loads]);
  const clear = (): void => {
    frame.current?.contentWindow?.getSelection()?.removeAllRanges();
    setSelected(null);
  };
  return [selected, clear];
}
