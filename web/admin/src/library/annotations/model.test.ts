import { describe, expect, it, vi } from 'vitest';
import { createAnnotation, createBookmark, createPageBookmark, itemsOf, toDocument } from './model';

const anchor = {
  scope: 'urn:isbn:1',
  source: 'text/ch1.xhtml',
  cfi: 'epubcfi(/6/4!/4/2/1:10)',
  text: 'It was a dark night',
  progression: 0.2,
};

describe('bookmarks', () => {
  it('saves a bookmark without a body using the bookmarking motivation', () => {
    const document = toDocument(createBookmark(anchor));
    expect(document.motivation).toBe('bookmarking');
    expect(document.body).toBeUndefined();
  });

  it('reads bookmarks written by the app', () => {
    const [item] = itemsOf({
      items: [
        {
          id: 'urn:uuid:1b4e28ba-2fa1-11d2-883f-0016d3cca427',
          motivation: 'bookmarking',
          modified: '2026-11-24T10:00:00Z',
          target: {
            scope: anchor.scope,
            selector: [
              {
                type: 'FragmentSelector',
                conformsTo: 'http://www.idpf.org/epub/linking/cfi/epub-cfi.html',
                value: anchor.cfi,
              },
            ],
          },
        },
      ],
    });
    expect(item?.kind).toBe('bookmark');
    expect(item?.cfi).toBe(anchor.cfi);
  });

  it('reads page bookmarks written by the comic and PDF readers in the app', () => {
    const [item] = itemsOf({
      items: [
        {
          id: 'urn:uuid:1b4e28ba-2fa1-11d2-883f-0016d3cca428',
          motivation: 'bookmarking',
          modified: '2026-11-24T10:00:00Z',
          target: {
            scope: anchor.scope,
            selector: [
              {
                type: 'FragmentSelector',
                conformsTo: 'http://tools.ietf.org/rfc/rfc3778',
                value: 'page=5',
              },
              { type: 'TextQuoteSelector', exact: 'Page 5' },
            ],
          },
        },
      ],
    });
    expect(item?.kind).toBe('bookmark');
    expect(item?.page).toBe(4);
    expect(item?.cfi).toBe('');
  });

  it('saves page bookmarks with a one based page fragment', () => {
    const bookmark = createPageBookmark({
      scope: anchor.scope,
      page: 9,
      text: 'Page 10',
      progression: 0.5,
    });
    const [item] = itemsOf({ items: [{ ...toDocument(bookmark) }] });
    expect(item?.page).toBe(9);
    expect(item?.kind).toBe('bookmark');
  });
});

describe('highlights', () => {
  it('creates a highlight when the page is served over plain http', () => {
    vi.stubGlobal('crypto', { getRandomValues: crypto.getRandomValues.bind(crypto) });
    try {
      const highlight = createAnnotation(anchor, 'yellow');
      expect(highlight.id).toMatch(
        /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
      );
    } finally {
      vi.unstubAllGlobals();
    }
  });
});
