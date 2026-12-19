import { describe, expect, it } from 'vitest';
import { AUDIT_AGE_PRESETS, LOG_SIZE_PRESETS, withCurrent } from './logRetention';

describe('log retention choices', () => {
  it('offers bounded ages only, from a week to ten years', () => {
    const days = AUDIT_AGE_PRESETS.map((preset) => preset.days);
    expect(days[0]).toBe(7);
    expect(days.at(-1)).toBe(3650);
  });

  it('keeps a stored value that is not a preset', () => {
    expect(withCurrent(LOG_SIZE_PRESETS, 750)).toEqual([500, 750, 1000, 2000, 5000, 10_000]);
    expect(withCurrent(LOG_SIZE_PRESETS, 2000)).toEqual([500, 1000, 2000, 5000, 10_000]);
    expect(withCurrent(LOG_SIZE_PRESETS, null)).toEqual([500, 1000, 2000, 5000, 10_000]);
  });
});
