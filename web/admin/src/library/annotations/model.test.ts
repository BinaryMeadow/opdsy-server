import { describe, expect, it } from 'vitest';
import { createBookmark, itemsOf, toDocument } from './model';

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
});
