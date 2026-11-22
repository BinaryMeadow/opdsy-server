import { describe, expect, it } from 'vitest';
import { chunkText, collectText, rangeFor, wordLength } from './readAloud';
import { extractSelection } from './selection';

describe('extractSelection', () => {
  it.each([
    ['  “Serendipity,” ', { word: 'Serendipity', phrase: null }],
    ['give up', { word: 'give', phrase: 'give up' }],
    ['ad\u00ADmire', { word: 'admire', phrase: null }],
    ["don't", { word: "don't", phrase: null }],
  ])('reads %j', (input, expected) => {
    expect(extractSelection(input)).toEqual(expected);
  });

  it.each(['', '   ', 'one two three four five', '1984', 'user@example.com', 'x'.repeat(121)])(
    'ignores %j',
    (input) => {
      expect(extractSelection(input)).toBeNull();
    },
  );
});

describe('chunkText', () => {
  it('keeps short sentences together and never exceeds the limit', () => {
    const text = 'One. Two! Three? '.repeat(30) + 'w'.repeat(500);
    const chunks = chunkText(text, 60);
    expect(chunks.length).toBeGreaterThan(1);
    for (const chunk of chunks) {
      expect(chunk.end - chunk.start).toBeLessThanOrEqual(60);
    }
    expect(chunks[0]?.start).toBe(0);
    expect(chunks.at(-1)?.end).toBe(text.length);
    expect(text.slice(chunks[0]?.start, chunks[0]?.end)).toMatch(/^One\. Two! Three\?/);
  });

  it('splits long sentences at spaces', () => {
    const text = 'alpha beta gamma delta epsilon zeta eta theta';
    const chunks = chunkText(text, 12);
    for (const chunk of chunks.slice(0, -1)) {
      expect(text.slice(chunk.start, chunk.end)).toMatch(/[a-z] $/);
    }
    expect(chunks.map((chunk) => text.slice(chunk.start, chunk.end)).join('')).toBe(text);
  });

  it('returns nothing for blank text', () => {
    expect(chunkText('  \n\n ')).toEqual([]);
  });
});

describe('collectText and rangeFor', () => {
  it('maps offsets back to the document across blocks', () => {
    const root = document.createElement('div');
    root.innerHTML = '<p>Hello <b>brave</b> world.</p><script>skip()</script><p>Next line</p>';
    const map = collectText(root);
    expect(map.text).not.toContain('skip');
    expect(map.text).toMatch(/^Hello brave world\.\s*\n\s*Next line$/);
    const start = map.text.indexOf('brave');
    expect(rangeFor(map, start, start + wordLength(map.text, start))?.toString()).toBe('brave');
    const next = map.text.indexOf('Next');
    expect(rangeFor(map, next, next + 4)?.toString()).toBe('Next');
  });
});
