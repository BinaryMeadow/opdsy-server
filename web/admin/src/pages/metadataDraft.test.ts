import { describe, expect, it } from 'vitest';
import type { BookMetadata } from '../api/types';
import {
  draftFromOverride,
  draftFromPublication,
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

  it('prefills from the file and keeps saved edits', () => {
    const draft = draftFromPublication(metadata, { title: 'Edited' });
    expect(draft.title).toBe('Edited');
    expect(draft.authors).toBe('Ada');
    expect(draft.seriesPosition).toBe('2');
    expect(draft.published).toBe('2020-01-02');
  });

  it('saves only the fields that differ from the file', () => {
    const draft = {
      ...draftFromPublication(metadata, null),
      series: 'Other',
      seriesPosition: '2.0',
    };
    const override = overrideFromDraft(draft, metadata);
    expect(override.series).toBe('Other');
    expect(override.title).toBeNull();
    expect(override.authors).toBeNull();
    expect(override.seriesPosition).toBeNull();
  });

  it('edits HTML descriptions as plain text and keeps formatting when unchanged', () => {
    const previous = {
      ...overrideFromDraft(draftFromOverride(null)),
      description: '<p>A <b>bold</b> start.</p><p>Second.</p>',
    };
    const draft = draftFromOverride(previous);
    expect(draft.description).toBe('A bold start.\n\nSecond.');
    expect(overrideFromDraft(draft, undefined, previous).description).toBe(previous.description);
    const edited = overrideFromDraft(
      { ...draft, description: 'New & <improved>.\n\nMore.' },
      undefined,
      previous,
    );
    expect(edited.description).toBe('<p>New &amp; &lt;improved&gt;.</p><p>More.</p>');
  });
});
