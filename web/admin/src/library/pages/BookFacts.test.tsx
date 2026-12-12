import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { initialiseI18n } from '../../i18n';
import type { WebPublicationDetail } from '../types';
import { BookColophon } from './BookFacts';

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

function pages(numberOfPages: number | null, estimatedPages: number | null): string | null {
  const detail = {
    card: { formats: [], published: null, language: null, added: '2026-11-28T00:00:00Z' },
    publisher: null,
    numberOfPages,
    estimatedPages,
    duration: null,
    contributors: [],
  } as unknown as WebPublicationDetail;
  void act(() => {
    root.render(
      <MemoryRouter>
        <BookColophon detail={detail} />
      </MemoryRouter>,
    );
  });
  const row = [...host.querySelectorAll('dl > div')].find(
    (item) => item.querySelector('dt')?.textContent === 'Pages',
  );
  return row?.querySelector('dd')?.textContent ?? null;
}

describe('BookColophon pages', () => {
  it('shows the exact page count when the book has one', () => {
    expect(pages(312, null)).toBe('312');
  });

  it('shows an estimate when only a word count is known', () => {
    expect(pages(null, 1200)).toBe('About 1,200');
  });

  it('hides the row when neither is known', () => {
    expect(pages(null, null)).toBeNull();
  });
});
