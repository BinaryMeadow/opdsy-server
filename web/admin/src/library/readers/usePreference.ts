import { useCallback, useState } from 'react';

const PREFIX = 'opdsy.reader.';

type Preference = string | number | boolean;

function sameKind<T extends Preference>(fallback: T): (value: unknown) => value is T {
  return (value: unknown): value is T =>
    typeof value === typeof fallback && (typeof value !== 'number' || Number.isFinite(value));
}

export function oneOf<T extends string>(options: readonly T[]): (value: unknown) => value is T {
  return (value: unknown): value is T =>
    typeof value === 'string' && (options as readonly string[]).includes(value);
}

export function isRate(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value) && value >= 0.25 && value <= 4;
}

export function readPreference<T extends Preference>(
  key: string,
  fallback: T,
  isValid: (value: unknown) => value is T = sameKind(fallback),
): T {
  try {
    const stored = localStorage.getItem(PREFIX + key);
    if (stored === null) {
      return fallback;
    }
    const value: unknown = JSON.parse(stored);
    return isValid(value) ? value : fallback;
  } catch {
    return fallback;
  }
}

export function usePreference<T extends Preference>(
  key: string,
  fallback: T,
  isValid?: (value: unknown) => value is T,
): [T, (value: T) => void] {
  const [value, setValue] = useState<T>(() => readPreference(key, fallback, isValid));
  const update = useCallback(
    (next: T) => {
      setValue(next);
      try {
        localStorage.setItem(PREFIX + key, JSON.stringify(next));
      } catch {
        return;
      }
    },
    [key],
  );
  return [value, update];
}
