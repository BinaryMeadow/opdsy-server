import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { initialiseI18n } from '../i18n';
import { Cover } from './Cards';
import { Rating } from './Rating';
import type { WebCard } from './types';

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

const card = (overrides: Partial<WebCard>): WebCard => ({
  id: 1,
  title: 'Amulet',
  authors: [],
  series: null,
  seriesPosition: null,
  formats: ['cbz'],
  kind: 'comic',
  added: '2026-01-01T00:00:00Z',
  published: null,
  language: null,
  cover: null,
  progress: null,
  unavailable: false,
  ...overrides,
});

const labels = (): (string | null)[] =>
  [...host.querySelectorAll('[role="img"]')].map((node) => node.getAttribute('aria-label'));

describe('Cover badges', () => {
  it.each([
    ['comic', 'Comic'],
    ['audiobook', 'Audiobook'],
    ['epub', 'Book'],
    ['pdf', 'Book'],
    ['collection', 'Collection'],
  ])('labels a %s card as %s', (kind, label) => {
    void act(() => {
      root.render(<Cover card={card({ kind })} />);
    });
    expect(labels()).toEqual([label]);
  });

  it('adds the favourite badge only to favourites', () => {
    void act(() => {
      root.render(<Cover card={card({ favourite: true })} />);
    });
    expect(labels()).toEqual(['Comic', 'Favourite']);
  });
});

describe('Rating', () => {
  it('gives the stars a text equivalent with count and source', () => {
    void act(() => {
      root.render(<Rating rating={{ value: 4.5, count: 1203, source: 'Hardcover' }} />);
    });
    expect(host.textContent).toContain('Rated 4.5 out of 5 from 1,203 ratings (Hardcover)');
    expect(host.querySelector('[aria-hidden="true"]')?.className).toMatch(/fill9/);
  });

  it('omits the count when it is unknown', () => {
    void act(() => {
      root.render(<Rating rating={{ value: 4, count: null, source: null }} compact />);
    });
    expect(host.querySelector('[title]')?.getAttribute('title')).toBe('Rated 4.0 out of 5');
  });
});
