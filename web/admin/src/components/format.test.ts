import { beforeAll, describe, expect, it } from 'vitest';
import { initialiseI18n } from '../i18n';
import { cx, formatBytes, formatDate, formatDateTime, formatDuration, plainText } from './format';

beforeAll(async () => {
  await initialiseI18n('en-GB');
});

describe('cx', () => {
  it('joins only non-empty class names', () => {
    expect(cx('a', false, null, undefined, '', 'b')).toBe('a b');
  });

  it('returns an empty string when nothing is set', () => {
    expect(cx(false, null)).toBe('');
  });
});

describe('formatBytes', () => {
  it('returns an empty string for missing values', () => {
    expect(formatBytes(null)).toBe('');
    expect(formatBytes(undefined)).toBe('');
  });

  it('keeps whole bytes below one kilobyte', () => {
    expect(formatBytes(0)).toBe('0 byte');
    expect(formatBytes(1023)).toBe('1,023 byte');
  });

  it('moves to the next unit at 1024 with one decimal place', () => {
    expect(formatBytes(1024)).toBe('1 kB');
    expect(formatBytes(1536)).toBe('1.5 kB');
    expect(formatBytes(5 * 1024 * 1024)).toBe('5 MB');
  });

  it('stops at terabytes for very large values', () => {
    expect(formatBytes(2048 * 1024 ** 4)).toBe('2,048 TB');
  });
});

describe('formatDuration', () => {
  it('returns an empty string for missing or invalid values', () => {
    expect(formatDuration(null)).toBe('');
    expect(formatDuration(undefined)).toBe('');
    expect(formatDuration(-1)).toBe('');
    expect(formatDuration(Number.NaN)).toBe('');
    expect(formatDuration(Number.POSITIVE_INFINITY)).toBe('');
  });

  it('uses minutes and padded seconds under one hour', () => {
    expect(formatDuration(0)).toBe('0:00');
    expect(formatDuration(65.9)).toBe('1:05');
    expect(formatDuration(3599)).toBe('59:59');
  });

  it('adds hours and pads minutes from one hour', () => {
    expect(formatDuration(3600)).toBe('1:00:00');
    expect(formatDuration(3725)).toBe('1:02:05');
  });
});

describe('formatDate and formatDateTime', () => {
  it('return an empty string for missing values', () => {
    expect(formatDate(null)).toBe('');
    expect(formatDateTime(undefined)).toBe('');
  });

  it('return invalid dates unchanged', () => {
    expect(formatDate('not a date')).toBe('not a date');
    expect(formatDateTime('not a date')).toBe('not a date');
  });

  it('format valid dates', () => {
    expect(formatDate('2024-03-05T12:00:00Z')).toBe('5 Mar 2024');
  });
});

describe('plainText', () => {
  it('returns no paragraphs for empty input', () => {
    expect(plainText(null)).toEqual([]);
    expect(plainText('   ')).toEqual([]);
  });

  it('splits block elements into trimmed lines', () => {
    expect(plainText('<p>One  <b>two</b></p><p>Three</p>Four<br>Five')).toEqual([
      'One two',
      'Three',
      'Four',
      'Five',
    ]);
  });
});
