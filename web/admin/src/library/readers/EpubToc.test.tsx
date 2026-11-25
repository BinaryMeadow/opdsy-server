import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import type { WebEpub } from '../types';
import { EpubToc } from './EpubToc';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

const item = (index: number, href: string, linear = true): WebEpub['spine'][number] => ({
  index,
  href,
  mediaType: 'text/html',
  linear,
  size: 100,
});

describe('EpubToc', () => {
  it('names chapters by position when the book has no contents', () => {
    const book: WebEpub = {
      fileId: 1,
      title: 'Story',
      direction: null,
      spine: [item(0, 'cover.html', false), item(1, 'part0001.html'), item(2, 'part0002.html')],
      toc: [],
    };
    void act(() => {
      root.render(<EpubToc book={book} current={1} onChoose={vi.fn()} onClose={vi.fn()} />);
    });
    const labels = [...host.querySelectorAll('li button')].map((b) => b.textContent);
    expect(labels).toEqual(['Chapter 2', 'Chapter 3']);
    expect(host.textContent).not.toContain('part0001');
  });
});
