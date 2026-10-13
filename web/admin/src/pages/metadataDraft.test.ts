import { describe, expect, it } from 'vitest';
import type { BookMetadata } from '../api/types';
import {
  draftFromOverride,
  draftProblem,
  extractedValue,
  overrideFromDraft,
} from './metadataDraft';

const metadata: BookMetadata = {
  title: 'Original',
  sortTitle: null,
  subtitle: null,
  contributors: [
    { name: 'Ada', role: 'Author' },
    { name: 'Ed', role: 'Editor' },
  ],
  language: 'en',
  publisher: null,
  description: null,
  published: '2020-01-02T00:00:00Z',
  series: { name: 'Saga', position: 2 },
  subjects: [{ name: 'Fiction' }],
};

describe('metadata drafts', () => {
  it('round trips an override', () => {
    const override = overrideFromDraft({
      ...draftFromOverride(null),
      title: ' New ',
      authors: 'A, B',
      seriesPosition: '1.5',
      published: '2021-03-04',
    });
    expect(override.title).toBe('New');
    expect(override.authors).toEqual(['A', 'B']);
    expect(override.seriesPosition).toBe(1.5);
    expect(override.tags).toBeNull();
    expect(draftFromOverride(override).authors).toBe('A, B');
  });

  it('reports invalid fields', () => {
    const draft = draftFromOverride(null);
    expect(draftProblem({ ...draft, seriesPosition: 'x' })).toBe('seriesPosition');
    expect(draftProblem({ ...draft, published: '2020' })).toBe('published');
    expect(draftProblem(draft)).toBeNull();
  });

  it('describes extracted values', () => {
    expect(extractedValue(metadata, 'authors')).toBe('Ada');
    expect(extractedValue(metadata, 'series')).toBe('Saga');
    expect(extractedValue(metadata, 'seriesPosition')).toBe('2');
    expect(extractedValue(metadata, 'tags')).toBe('Fiction');
    expect(extractedValue(metadata, 'published')).toBe('2020-01-02');
    expect(extractedValue(metadata, 'title')).toBe('Original');
    expect(extractedValue(metadata, 'publisher')).toBe('');
  });
});
