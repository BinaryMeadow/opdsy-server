import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { ActiveFilters } from './ActiveFilters';
import { parseBrowse } from './query';
import type { WebFacets, WebLibrarySummary } from './types';

const libraries = vi.hoisted(() => ({ data: undefined as WebLibrarySummary[] | undefined }));

vi.mock('./api', () => ({
  useWebLibraries: () => libraries,
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  libraries.data = undefined;
  void act(() => {
    root.render(null);
  });
});

const facets = {
  libraries: [{ value: '1', label: 'Adult books', count: 3 }],
  formats: [],
  authors: [],
  series: [],
  tags: [],
  languages: [],
} as unknown as WebFacets;

function chips(params: string, facetData: WebFacets | undefined, settled: boolean): string[] {
  void act(() => {
    root.render(
      <ActiveFilters
        state={parseBrowse(new URLSearchParams(params))}
        facets={facetData}
        settled={settled}
        onChange={() => undefined}
      />,
    );
  });
  return [...host.querySelectorAll('li > button > span')].map((node) => node.textContent);
}

describe('ActiveFilters', () => {
  it('does not show a raw library id while facets load', () => {
    expect(chips('library=1', undefined, false)).toEqual([]);
  });

  it('names the library from the libraries list before facets arrive', () => {
    libraries.data = [{ id: 3, name: 'Comics', count: 9 }];
    expect(chips('library=3', undefined, false)).toEqual(['Comics']);
  });

  it('names the library from the facets once loaded', () => {
    expect(chips('library=1', facets, true)).toEqual(['Adult books']);
  });
});
