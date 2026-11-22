import { describe, expect, it } from 'vitest';
import { markAt, wordMarks } from './wordMarks';

describe('wordMarks', () => {
  it('weights words by letters and pauses', () => {
    const marks = wordMarks('Hi, there. 42');

    expect(marks.starts).toEqual([0, 4, 11]);
    expect(marks.lengths).toEqual([3, 6, 2]);
    expect(marks.ends).toEqual([6, 17, 26]);
  });

  it('maps playback position to the spoken word', () => {
    const marks = wordMarks('Hi, there. 42');

    expect(markAt(marks, 0)).toBe(0);
    expect(markAt(marks, 0.5)).toBe(1);
    expect(markAt(marks, 1)).toBe(2);
    expect(markAt(wordMarks('   '), 0.5)).toBe(-1);
  });
});
