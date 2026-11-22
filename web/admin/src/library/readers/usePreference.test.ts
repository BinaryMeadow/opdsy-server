import { afterEach, describe, expect, it } from 'vitest';
import { isRate, oneOf, readPreference } from './usePreference';

const tones = oneOf(['light', 'sepia', 'dark', 'black'] as const);

function store(key: string, value: string): void {
  localStorage.setItem(`opdsy.reader.${key}`, value);
}

afterEach(() => {
  localStorage.clear();
});

describe('reader preferences', () => {
  it('returns a stored value that passes validation', () => {
    store('epub.theme', '"sepia"');
    expect(readPreference('epub.theme', 'dark', tones)).toBe('sepia');
  });

  it('falls back when a stored union value is unknown', () => {
    store('epub.theme', '"neon"');
    expect(readPreference('epub.theme', 'dark', tones)).toBe('dark');
  });

  it('falls back when the stored value has the wrong type or is corrupt', () => {
    store('comic.double', '"yes"');
    expect(readPreference('comic.double', false)).toBe(false);
    store('epub.fontSize', '{not json');
    expect(readPreference('epub.fontSize', 110)).toBe(110);
  });

  it('rejects out of range rates', () => {
    store('audio.speed', '-2');
    expect(readPreference('audio.speed', 1, isRate)).toBe(1);
    store('audio.speed', '1.5');
    expect(readPreference('audio.speed', 1, isRate)).toBe(1.5);
  });
});
