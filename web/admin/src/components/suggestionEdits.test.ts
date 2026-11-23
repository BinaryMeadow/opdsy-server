import { describe, expect, it } from 'vitest';
import type { MetadataValues } from '../api/metadata';
import { draftError, initialDraft, toEdits } from './suggestionEdits';

const proposed: MetadataValues = {
  title: 'Chamber',
  subtitle: null,
  authors: ['J.K. Rowling', 'Mary GrandPré'],
  description: '<p>One</p><p>Two</p>',
  publisher: 'Bloomsbury',
  published: '1998-07-02',
  language: 'en',
  series: 'Harry Potter',
  seriesPosition: 2,
  tags: ['Fantasy', 'Magic'],
  coverUrl: null,
};

describe('suggestion edits', () => {
  it('sends nothing when the draft is unchanged', () => {
    const initial = initialDraft(proposed);
    expect(toEdits({ ...initial }, initial, ['title', 'authors', 'description'])).toBeUndefined();
  });

  it('sends only changed values for selected fields', () => {
    const initial = initialDraft(proposed);
    const draft = {
      ...initial,
      title: 'Ignored',
      authors: 'J. K. Rowling\n\n  Mary GrandPré ',
      description: 'First <b>bit</b>\n\nSecond',
      tags: 'Fantasy, , Wizards',
      seriesPosition: '2.5',
    };
    expect(toEdits(draft, initial, ['authors', 'description', 'tags', 'series'])).toEqual({
      authors: ['J. K. Rowling', 'Mary GrandPré'],
      description: '<p>First &lt;b&gt;bit&lt;/b&gt;</p><p>Second</p>',
      tags: ['Fantasy', 'Wizards'],
      seriesPosition: 2.5,
    });
  });

  it('flags malformed dates and positions on selected fields only', () => {
    const draft = { ...initialDraft(proposed), published: '1998', seriesPosition: 'two' };
    expect(draftError(draft, ['published', 'series'])).toBe('published');
    expect(draftError(draft, ['series'])).toBe('seriesPosition');
    expect(draftError(draft, ['title'])).toBeNull();
  });
});
