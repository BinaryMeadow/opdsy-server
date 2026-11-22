import type { RefObject } from 'react';
import { useCallback, useEffect, useState } from 'react';
import type { SelectedText } from './selection';
import { extractSelection } from './selection';

export interface Anchored extends SelectedText {
  x: number;
  y: number;
  above: boolean;
}

function anchor(frame: HTMLIFrameElement): Anchored | null {
  const selection = frame.contentWindow?.getSelection() ?? null;
  if (selection === null || selection.isCollapsed || selection.rangeCount === 0) {
    return null;
  }
  const picked = extractSelection(selection.toString());
  if (picked === null) {
    return null;
  }
  const rect = selection.getRangeAt(0).getBoundingClientRect();
  const height = frame.clientHeight;
  const above = rect.bottom + 56 > height;
  return {
    ...picked,
    x: Math.min(
      frame.clientWidth - 60,
      Math.max(60, frame.offsetLeft + rect.left + rect.width / 2),
    ),
    y: frame.offsetTop + (above ? rect.top - 8 : rect.bottom + 8),
    above,
  };
}

export function useSelectionDefine(
  frame: RefObject<HTMLIFrameElement | null>,
  loads: number,
  enabled: boolean,
): [Anchored | null, () => void] {
  const [selected, setSelected] = useState<Anchored | null>(null);
  useEffect(() => {
    const element = frame.current;
    const doc = element?.contentDocument ?? null;
    const win = element?.contentWindow ?? null;
    if (!enabled || element === null || doc === null || win === null) {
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
  }, [frame, loads, enabled]);
  const clear = useCallback(() => {
    setSelected(null);
  }, []);
  return [enabled ? selected : null, clear];
}
