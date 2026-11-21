export type Move = 'next' | 'previous' | 'first' | 'last';

export function spreads(count: number, double: boolean): number[][] {
  const pages = Array.from({ length: Math.max(0, count) }, (_value, index) => index);
  if (!double) {
    return pages.map((page) => [page]);
  }
  const result: number[][] = pages.slice(0, 1).map((page) => [page]);
  for (let index = 1; index < pages.length; index += 2) {
    result.push(pages.slice(index, index + 2));
  }
  return result;
}

export function spreadIndex(groups: readonly number[][], page: number): number {
  const found = groups.findIndex((group) => group.includes(page));
  return found < 0 ? 0 : found;
}

export function move(groups: readonly number[][], page: number, direction: Move): number {
  if (groups.length === 0) {
    return 0;
  }
  const current = spreadIndex(groups, page);
  const target = {
    next: Math.min(current + 1, groups.length - 1),
    previous: Math.max(current - 1, 0),
    first: 0,
    last: groups.length - 1,
  }[direction];
  return groups[target]?.[0] ?? 0;
}

const KEYS: Record<string, Move> = {
  PageDown: 'next',
  ' ': 'next',
  PageUp: 'previous',
  Home: 'first',
  End: 'last',
};

export function keyMove(key: string, rtl: boolean): Move | null {
  if (key === 'ArrowRight') {
    return rtl ? 'previous' : 'next';
  }
  if (key === 'ArrowLeft') {
    return rtl ? 'next' : 'previous';
  }
  return KEYS[key] ?? null;
}

export function swipeMove(deltaX: number, deltaY: number, rtl: boolean): Move | null {
  if (Math.abs(deltaX) < 48 || Math.abs(deltaX) < Math.abs(deltaY) * 1.5) {
    return null;
  }
  const forward = deltaX < 0;
  return forward !== rtl ? 'next' : 'previous';
}

export function preloadIndices(groups: readonly number[][], page: number, ahead = 2): number[] {
  const current = spreadIndex(groups, page);
  return groups.slice(current + 1, current + 1 + ahead).flat();
}
