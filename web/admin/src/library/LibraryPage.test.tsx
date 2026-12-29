import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { t } from 'i18next';
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { formatNumber } from '../components/format';
import { initialiseI18n } from '../i18n';
import { LibraryPage } from './LibraryPage';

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

describe('LibraryPage', () => {
  it('shows the book count beside the title with a thousands separator', () => {
    const count = t('library.browse.count', { count: 12754, formatted: formatNumber(12754) });
    void act(() => {
      root.render(
        <LibraryPage title="Browse" count={count}>
          <p>Books</p>
        </LibraryPage>,
      );
    });

    const badge = host.querySelector('h1 + [aria-live="polite"]');
    expect(badge?.textContent).toBe('12,754 books');
  });

  it('uses the singular for one book', () => {
    expect(t('library.browse.count', { count: 1, formatted: formatNumber(1) })).toBe('1 book');
  });

  it('shows no count when none is given', () => {
    void act(() => {
      root.render(
        <LibraryPage title="Browse">
          <p>Books</p>
        </LibraryPage>,
      );
    });

    expect(host.querySelector('[aria-live="polite"]')).toBeNull();
  });
});
