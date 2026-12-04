import { describe, expect, it } from 'vitest';
import { cfiSpine, cfiToRange, rangeToCfi } from './cfi';

const XHTML = `<?xml version="1.0" encoding="UTF-8"?><html xmlns="http://www.w3.org/1999/xhtml"><head><title>T</title></head>
<body id="b1">
  <h1>Chapter <em>One</em></h1>
  <p>It was a bright <!-- c --> cold day in April, and the clocks were striking thirteen.</p>
  <p id="p(2)">Second <b>bold</b> paragraph with <i>italic</i> words.</p>
</body></html>`;

function load(): Document {
  return new DOMParser().parseFromString(XHTML, 'application/xhtml+xml');
}

function between(start: [Node, number], end: [Node, number]): Range {
  const range = new Range();
  range.setStart(...start);
  range.setEnd(...end);
  return range;
}

describe('cfi', () => {
  it('writes the same range CFIs as foliate', () => {
    const doc = load();
    const at = (selector: string, child: number): Node => {
      const node = doc.querySelector(selector)?.childNodes[child];
      if (node === undefined) {
        throw new Error(selector);
      }
      return node;
    };
    const cases: [Range, string][] = [
      [between([at('p', 0), 3], [at('p', 0), 9]), 'epubcfi(/6/8!/4[b1]/4,/1:3,/1:9)'],
      [between([at('p', 0), 0], [at('p', 2), 10]), 'epubcfi(/6/8!/4[b1]/4,/1:0,/1:26)'],
      [
        between([at('p', 2), 2], [at('p + p', 4), 3]),
        'epubcfi(/6/8!/4[b1],/4/1:18,/6[p^(2^)]/5:3)',
      ],
      [
        between([at('em', 0), 0], [at('b', 0), 2]),
        'epubcfi(/6/8!/4[b1],/2/2/1:0,/6[p^(2^)]/2/1:2)',
      ],
    ];
    for (const [range, expected] of cases) {
      expect(rangeToCfi(range, 3)).toBe(expected);
      expect(cfiToRange(doc, expected)?.range.toString()).toBe(range.toString());
    }
  });

  it('reads the spine index', () => {
    expect(cfiSpine('epubcfi(/6/8!/4,/1:0,/1:2)')).toBe(3);
    expect(cfiSpine('nonsense')).toBeNull();
    expect(cfiToRange(load(), 'nonsense')).toBeNull();
  });

  it('rejects long runs of escape characters quickly', () => {
    const started = performance.now();
    expect(cfiToRange(load(), `epubcfi(/6/8!/9[${'^\\'.repeat(30)})`)).toBeNull();
    expect(performance.now() - started).toBeLessThan(500);
  });
});
