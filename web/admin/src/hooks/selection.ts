import { useCallback, useState } from 'react';

function withIds(current: ReadonlySet<number>, ids: readonly number[], on: boolean): Set<number> {
  const next = new Set(current);
  for (const id of ids) {
    if (on) {
      next.add(id);
    } else {
      next.delete(id);
    }
  }
  return next;
}

/** A set of selected ids with toggle, bulk toggle and clear helpers. */
export function useSelection(): [
  Set<number>,
  (id: number) => void,
  (ids: number[], on: boolean) => void,
  () => void,
] {
  const [selected, setSelected] = useState<Set<number>>(() => new Set());
  const toggle = useCallback((id: number) => {
    setSelected((current) => {
      const next = new Set(current);
      if (!next.delete(id)) {
        next.add(id);
      }
      return next;
    });
  }, []);
  const toggleAll = useCallback((ids: number[], on: boolean) => {
    setSelected((current) => withIds(current, ids, on));
  }, []);
  const clear = useCallback(() => {
    setSelected(new Set());
  }, []);
  return [selected, toggle, toggleAll, clear];
}
