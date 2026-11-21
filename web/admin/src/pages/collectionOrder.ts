export function moveItem<T>(items: readonly T[], from: number, to: number): T[] {
  if (from === to || from < 0 || from >= items.length || to < 0 || to >= items.length) {
    return [...items];
  }
  const result = [...items];
  const [moved] = result.splice(from, 1);
  if (moved !== undefined) {
    result.splice(to, 0, moved);
  }
  return result;
}
