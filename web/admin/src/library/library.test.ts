import { describe, expect, it } from 'vitest';
import { folderFavouritePath } from './api';
import { folderLink, recommendedAfter } from './pages/HomePage';
import {
  audioPoint,
  audioPosition,
  comicIndex,
  comicPosition,
  deviceId,
  epubPoint,
  epubPosition,
  parseDocument,
  pdfPage,
  pdfPosition,
  toDocument,
} from './progression';
import type { ProgressionDocument } from './progression';
import {
  activeFilters,
  apiQuery,
  browseParams,
  clearFilters,
  parseBrowse,
  withFilter,
} from './query';
import { keyMove, move, preloadIndices, spreads, swipeMove } from './readers/comicNav';

const device = { id: 'urn:opdsy:web:test', name: 'Web' };

function stored(position: ReturnType<typeof comicPosition>): ProgressionDocument {
  return JSON.parse(JSON.stringify(toDocument(position, device))) as ProgressionDocument;
}

describe('progression mapping', () => {
  it('writes an OPDS progression document and keeps the device id', () => {
    const memory = new Map<string, string>();
    const storage = {
      getItem: (key: string) => memory.get(key) ?? null,
      setItem: (key: string, value: string) => memory.set(key, value),
    };
    const id = deviceId(storage);
    expect(id).toMatch(/^urn:opdsy:web:[0-9a-f-]{36}$/);
    expect(deviceId(storage)).toBe(id);
    const fresh = new Map<string, string>();
    const insecure = deviceId(
      {
        getItem: (key: string) => fresh.get(key) ?? null,
        setItem: (key: string, value: string) => fresh.set(key, value),
      },
      { getRandomValues: (array) => crypto.getRandomValues(array) },
    );
    expect(insecure).toMatch(
      /^urn:opdsy:web:[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
    );
    const document = toDocument({ progression: 1.4 }, device, new Date('2025-01-02T03:04:05Z'));
    expect(document).toEqual({
      modified: '2025-01-02T03:04:05.000Z',
      device,
      progression: 1,
    });
  });

  it('maps comic pages to page references the OPDS server understands', () => {
    const position = comicPosition(7, 3, 10);
    expect(position.progression).toBe(0.3);
    expect(position.references).toEqual(['/opds/v2/publications/7/pages/3']);
    expect(comicPosition(7, 9, 10).progression).toBe(1);
    expect(comicIndex(stored(position), 7, 10)).toBe(3);
    expect(comicIndex({ ...stored(position), references: [] }, 7, 10)).toBe(3);
    expect(comicIndex(stored(comicPosition(8, 3, 10)), 7, 10)).toBe(3);
    expect(comicIndex(null, 7, 10)).toBe(0);
    expect(comicIndex({ ...stored(position), references: ['#page=6'] }, 7, 10)).toBe(5);
  });

  it('maps PDF pages to page fragments', () => {
    expect(pdfPosition(5, 20)).toEqual({ progression: 0.2, references: ['#page=5'] });
    expect(pdfPosition(20, 20).progression).toBe(1);
    expect(pdfPage(stored(pdfPosition(5, 20)), 20)).toBe(5);
    expect(pdfPage({ ...stored(pdfPosition(5, 20)), references: [], progression: 0.5 }, 20)).toBe(
      11,
    );
    expect(pdfPage(null, 20)).toBe(1);
  });

  it('maps EPUB spine positions to total progression and back', () => {
    const spine = [
      { href: 'a.xhtml' },
      { href: 'b.xhtml' },
      { href: 'c.xhtml' },
      { href: 'd.xhtml' },
    ];
    const position = epubPosition({ index: 1, fraction: 0.5 }, spine);
    expect(position.progression).toBe(0.375);
    expect(position.locator?.href).toBe('b.xhtml');
    expect(position.locator?.locations.totalProgression).toBe(0.375);
    expect(epubPoint(stored(position), spine)).toEqual({ index: 1, fraction: 0.5 });
    const fromApp = { ...stored(position), progression: 0.625 };
    Reflect.deleteProperty(fromApp, 'locator');
    expect(epubPoint(fromApp, spine)).toEqual({ index: 2, fraction: 0.5 });
    expect(epubPosition({ index: 3, fraction: 1 }, spine).progression).toBe(1);
  });

  it('weights EPUB progression by section size like the app reader', () => {
    const spine = [
      { href: 'cover.xhtml', linear: false, size: 5000 },
      { href: 'a.xhtml', linear: true, size: 1000 },
      { href: 'b.xhtml', linear: true, size: 1000 },
      { href: 'c.xhtml', linear: true, size: 8000 },
    ];
    const position = epubPosition({ index: 3, fraction: 0.5 }, spine);
    expect(position.progression).toBe(0.6);
    const fromApp = { ...stored(position), progression: 0.15 };
    Reflect.deleteProperty(fromApp, 'locator');
    expect(epubPoint(fromApp, spine)).toEqual({ index: 2, fraction: 0.5 });
    expect(epubPoint({ ...fromApp, progression: 0.6 }, spine)).toEqual({ index: 3, fraction: 0.5 });
    expect(epubPoint({ ...fromApp, progression: 1 }, spine)).toEqual({ index: 3, fraction: 1 });
    expect(epubPosition({ index: 3, fraction: 1 }, spine).progression).toBe(1);
  });

  it('never rounds a stored position back into the previous page or section', () => {
    const device = { id: 'd', name: 'Web' };
    const comic = toDocument(comicPosition(7, 1, 3), device).progression;
    expect(Math.floor(comic * 3)).toBe(1);
    const spine = [
      { href: 'a.xhtml', linear: true, size: 849686 },
      { href: 'b.xhtml', linear: true, size: 130592 },
    ];
    const start = toDocument(epubPosition({ index: 1, fraction: 0 }, spine), device);
    expect(start.progression).toBeGreaterThanOrEqual(849686 / 980278);
    expect(toDocument({ progression: 0.5 }, device).progression).toBe(0.5);
  });

  it('maps audiobook time across tracks', () => {
    const tracks = [
      { href: 't1', start: 0, duration: 100 },
      { href: 't2', start: 100, duration: 300 },
    ];
    const position = audioPosition({ track: 1, time: 100 }, tracks);
    expect(position.progression).toBe(0.5);
    expect(audioPoint(stored(position), tracks)).toEqual({ track: 1, time: 100 });
    const fromApp = { ...stored(position), progression: 0.125 };
    delete fromApp.locator;
    expect(audioPoint(fromApp, tracks)).toEqual({ track: 0, time: 50 });
    const remote = [
      { href: 'https://books.example/opds/v2/publications/7/files/3', start: 0, duration: 100 },
      { href: 'https://books.example/opds/v2/publications/7/files/4', start: 100, duration: 300 },
    ];
    const fromOtherHost = stored(audioPosition({ track: 1, time: 42 }, remote));
    fromOtherHost.locator = {
      href: 'http://192.168.1.2:8080/opds/v2/publications/7/files/4#t=42',
      locations: { fragments: ['t=42'] },
    };
    expect(audioPoint(fromOtherHost, remote)).toEqual({ track: 1, time: 42 });
    const fromOpds12 = stored(audioPosition({ track: 1, time: 42 }, remote));
    fromOpds12.locator = {
      href: 'http://10.0.2.2:8080/opds/v1.2/publications/7/files/4',
      locations: { position: 2, totalProgression: 0.1, fragments: ['t=42'] },
    };
    expect(audioPoint(fromOpds12, remote)).toEqual({ track: 1, time: 42 });
  });

  it('treats an empty body as no progression', () => {
    expect(parseDocument('')).toBeNull();
    expect(parseDocument('{nope')).toBeNull();
    expect(parseDocument('{"progression":0.5}')?.progression).toBe(0.5);
  });
});

describe('browse state', () => {
  it('reads and writes the URL, ignoring invalid values', () => {
    const state = parseBrowse(
      new URLSearchParams('q=dune&library=2&author=x&status=read&sort=added&page=3&view=table'),
    );
    expect(state).toMatchObject({
      q: 'dune',
      library: 2,
      author: null,
      status: 'read',
      sort: 'added',
      page: 3,
      view: 'table',
    });
    expect(browseParams(state).toString()).toBe(
      'q=dune&library=2&status=read&sort=added&page=3&view=table',
    );
    expect(apiQuery(state, 96, 48)).toBe('q=dune&library=2&status=read&sort=added&skip=96&take=48');
    expect(parseBrowse(new URLSearchParams('status=bogus&page=-1&tag=0'))).toMatchObject({
      status: null,
      page: 1,
      tag: null,
    });
  });

  it('resets the page when filters change and clears them', () => {
    const state = parseBrowse(new URLSearchParams('page=4&q=x'));
    const filtered = withFilter(withFilter(state, 'format', 'application/epub+zip'), 'series', 5);
    expect(filtered).toMatchObject({ page: 1, format: 'application/epub+zip', series: 5 });
    expect(activeFilters(filtered)).toEqual(['series', 'format']);
    expect(activeFilters(clearFilters(filtered))).toEqual([]);
    expect(clearFilters(filtered).q).toBe('x');
  });

  it('round trips the favourites filter', () => {
    const state = parseBrowse(new URLSearchParams('favourite=true'));
    expect(state.favourite).toBe('true');
    expect(browseParams(state).toString()).toBe('favourite=true');
    expect(activeFilters(state)).toEqual(['favourite']);
    expect(withFilter(state, 'favourite', null).favourite).toBeNull();
    expect(parseBrowse(new URLSearchParams('favourite=yes')).favourite).toBeNull();
  });

  it('keeps a folder only within a library and drops it when the library changes', () => {
    const state = parseBrowse(new URLSearchParams('library=3&folder=/Amulet/Book%201/'));
    expect(state.folder).toBe('Amulet/Book 1');
    expect(apiQuery(state, 0, 10)).toContain('folder=Amulet%2FBook+1');
    expect(parseBrowse(new URLSearchParams('folder=Amulet')).folder).toBeNull();
    expect(parseBrowse(new URLSearchParams('library=3&folder=a/../b')).folder).toBeNull();
    expect(withFilter(state, 'format', 'application/pdf').folder).toBe('Amulet/Book 1');
    expect(withFilter(state, 'library', 4).folder).toBeNull();
    expect(clearFilters(state).folder).toBeNull();
  });
});

describe('comic navigation', () => {
  it('groups pages into spreads with the cover alone', () => {
    expect(spreads(5, false)).toEqual([[0], [1], [2], [3], [4]]);
    expect(spreads(6, true)).toEqual([[0], [1, 2], [3, 4], [5]]);
    const groups = spreads(6, true);
    expect(move(groups, 2, 'next')).toBe(3);
    expect(move(groups, 1, 'previous')).toBe(0);
    expect(move(groups, 0, 'previous')).toBe(0);
    expect(move(groups, 0, 'last')).toBe(5);
    expect(preloadIndices(groups, 0)).toEqual([1, 2, 3, 4]);
  });

  it('follows the reading direction for keys and swipes', () => {
    expect(keyMove('ArrowRight', false)).toBe('next');
    expect(keyMove('ArrowRight', true)).toBe('previous');
    expect(keyMove('ArrowLeft', true)).toBe('next');
    expect(keyMove('End', false)).toBe('last');
    expect(keyMove('a', false)).toBeNull();
    expect(swipeMove(-80, 5, false)).toBe('next');
    expect(swipeMove(-80, 5, true)).toBe('previous');
    expect(swipeMove(-20, 0, false)).toBeNull();
    expect(swipeMove(-80, 90, false)).toBeNull();
  });
});

describe('folder favourites', () => {
  it('encodes each folder segment in the favourite path', () => {
    expect(folderFavouritePath(3, 'Comics/Non fiction & more')).toBe(
      '/api/library/favourites/folders/3/Comics/Non%20fiction%20%26%20more',
    );
    expect(folderFavouritePath(3, '')).toBe('/api/library/favourites/folders/3/');
  });

  it('links a favourite folder to the browse view', () => {
    expect(
      folderLink({
        libraryId: 2,
        path: 'Comics/Monstress',
        name: 'Monstress',
        count: 4,
        cover: null,
      }),
    ).toBe('/browse?library=2&folder=Comics%2FMonstress');
    expect(folderLink({ libraryId: 2, path: '', name: 'Comics', count: 9, cover: null })).toBe(
      '/browse?library=2',
    );
  });
});

describe('home shelf order', () => {
  const shelf = (key: string) => ({ key, title: key, libraryId: null, total: 0, items: [] });

  it('shows Recommended after Favourites', () => {
    expect(recommendedAfter([shelf('continue'), shelf('favourites'), shelf('recent')])).toBe(1);
    expect(recommendedAfter([shelf('favourites'), shelf('recent')])).toBe(0);
  });

  it('falls back to after Continue reading, then first', () => {
    expect(recommendedAfter([shelf('continue'), shelf('recent')])).toBe(0);
    expect(recommendedAfter([shelf('recent'), shelf('library')])).toBe(-1);
  });
});
