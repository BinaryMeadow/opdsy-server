import type { MetadataValues, SuggestionEdits } from '../api/metadata';
import { plainText } from './format';

export type Draft = Record<string, string>;

const DATE = /^\d{4}-\d{2}-\d{2}$/;

function escapeHtml(value: string): string {
  return value
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;');
}

function lines(value: string, separator: RegExp): string[] {
  return value
    .split(separator)
    .map((item) => item.trim())
    .filter((item) => item !== '');
}

export function initialDraft(values: MetadataValues): Draft {
  return {
    title: values.title ?? '',
    subtitle: values.subtitle ?? '',
    authors: values.authors.join('\n'),
    description: plainText(values.description).join('\n\n'),
    publisher: values.publisher ?? '',
    published: values.published ?? '',
    language: values.language ?? '',
    series: values.series ?? '',
    seriesPosition: values.seriesPosition === null ? '' : String(values.seriesPosition),
    tags: values.tags.join(', '),
  };
}

export function draftError(draft: Draft, fields: readonly string[]): string | null {
  if (fields.includes('published') && draft.published !== '' && !DATE.test(draft.published ?? '')) {
    return 'published';
  }
  if (
    fields.includes('series') &&
    draft.seriesPosition !== '' &&
    !Number.isFinite(Number(draft.seriesPosition))
  ) {
    return 'seriesPosition';
  }
  return null;
}

type Convert = (value: string) => SuggestionEdits;

const CONVERSIONS: readonly (readonly [key: string, field: string, convert: Convert])[] = [
  ['title', 'title', (title) => ({ title })],
  ['subtitle', 'subtitle', (subtitle) => ({ subtitle })],
  ['publisher', 'publisher', (publisher) => ({ publisher })],
  ['published', 'published', (published) => ({ published })],
  ['language', 'language', (language) => ({ language })],
  ['authors', 'authors', (value) => ({ authors: lines(value, /\n/) })],
  ['tags', 'tags', (value) => ({ tags: lines(value, /,/) })],
  [
    'description',
    'description',
    (value) => ({
      description: lines(value, /\n\s*\n/)
        .map((paragraph) => `<p>${escapeHtml(paragraph)}</p>`)
        .join(''),
    }),
  ],
  ['series', 'series', (series) => ({ series })],
  [
    'seriesPosition',
    'series',
    (value) => (value.trim() === '' ? {} : { seriesPosition: Number(value) }),
  ],
];

export function toEdits(
  draft: Draft,
  initial: Draft,
  fields: readonly string[],
): SuggestionEdits | undefined {
  const edits: SuggestionEdits = {};
  for (const [key, field, convert] of CONVERSIONS) {
    const value = draft[key] ?? '';
    if (fields.includes(field) && value !== (initial[key] ?? '')) {
      Object.assign(edits, convert(value));
    }
  }
  return Object.keys(edits).length === 0 ? undefined : edits;
}
