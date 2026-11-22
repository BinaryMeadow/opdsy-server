import { splitList } from '../api/libraries';
import type { BookMetadata, MetadataOverride } from '../api/types';

export const TEXT_FIELDS = [
  'title',
  'subtitle',
  'sortTitle',
  'authors',
  'series',
  'seriesPosition',
  'language',
  'publisher',
  'published',
  'tags',
] as const;

export type DraftField = (typeof TEXT_FIELDS)[number] | 'description';

export type MetadataDraft = Record<DraftField, string>;

function text(value: string | null | undefined): string {
  return value ?? '';
}

function joined(values: readonly string[] | null | undefined): string {
  return (values ?? []).join(', ');
}

export function draftFromOverride(override: MetadataOverride | null): MetadataDraft {
  const source: MetadataOverride = override ?? {};
  return {
    title: text(source.title),
    subtitle: text(source.subtitle),
    sortTitle: text(source.sortTitle),
    authors: joined(source.authors),
    series: text(source.series),
    seriesPosition: String(source.seriesPosition ?? ''),
    language: text(source.language),
    publisher: text(source.publisher),
    published: text(source.published).slice(0, 10),
    tags: joined(source.tags),
    description: text(source.description),
  };
}

function optional(value: string): string | null {
  const trimmed = value.trim();
  return trimmed === '' ? null : trimmed;
}

function optionalList(value: string): string[] | null {
  const items = splitList(value);
  return items.length === 0 ? null : items;
}

export function overrideFromDraft(
  draft: MetadataDraft,
  extracted?: BookMetadata,
): MetadataOverride {
  const changed = extracted === undefined ? draft : unchanged(draft, extracted);
  return toOverride(changed);
}

function same(field: DraftField, left: string, right: string): boolean {
  if (field === 'authors' || field === 'tags') {
    return splitList(left).join('\n') === splitList(right).join('\n');
  }
  if (field === 'seriesPosition') {
    return left.trim() === right.trim() || (left.trim() !== '' && Number(left) === Number(right));
  }
  return left.trim() === right.trim();
}

function unchanged(draft: MetadataDraft, extracted: BookMetadata): MetadataDraft {
  const result = { ...draft };
  for (const field of Object.keys(draft) as DraftField[]) {
    if (same(field, draft[field], extractedValue(extracted, field))) {
      result[field] = '';
    }
  }
  return result;
}

function toOverride(draft: MetadataDraft): MetadataOverride {
  const position = optional(draft.seriesPosition);
  return {
    title: optional(draft.title),
    subtitle: optional(draft.subtitle),
    sortTitle: optional(draft.sortTitle),
    authors: optionalList(draft.authors),
    series: optional(draft.series),
    seriesPosition: position === null ? null : Number(position),
    language: optional(draft.language),
    publisher: optional(draft.publisher),
    published: optional(draft.published),
    tags: optionalList(draft.tags),
    description: optional(draft.description),
  };
}

export function draftProblem(draft: MetadataDraft): 'seriesPosition' | 'published' | null {
  const position = draft.seriesPosition.trim();
  if (position !== '' && !Number.isFinite(Number(position))) {
    return 'seriesPosition';
  }
  const published = draft.published.trim();
  if (published !== '' && !/^\d{4}-\d{2}-\d{2}$/.test(published)) {
    return 'published';
  }
  return null;
}

type SimpleField = 'title' | 'subtitle' | 'sortTitle' | 'language' | 'publisher' | 'description';

const DERIVED: Record<Exclude<DraftField, SimpleField>, (metadata: BookMetadata) => string> = {
  authors: (metadata) =>
    metadata.contributors
      .filter((contributor) => contributor.role.toLowerCase() === 'author')
      .map((contributor) => contributor.name)
      .join(', '),
  series: (metadata) => metadata.series?.name ?? '',
  seriesPosition: (metadata) => String(metadata.series?.position ?? ''),
  tags: (metadata) => metadata.subjects.map((subject) => subject.name).join(', '),
  published: (metadata) => (metadata.published ?? '').slice(0, 10),
};

function isDerived(field: DraftField): field is Exclude<DraftField, SimpleField> {
  return field in DERIVED;
}

export function extractedValue(metadata: BookMetadata, field: DraftField): string {
  return isDerived(field) ? DERIVED[field](metadata) : (metadata[field] ?? '');
}

export function draftFromPublication(
  extracted: BookMetadata,
  override: MetadataOverride | null,
): MetadataDraft {
  const edited = draftFromOverride(override);
  const result = { ...edited };
  for (const field of Object.keys(edited) as DraftField[]) {
    if (edited[field] === '') {
      result[field] = extractedValue(extracted, field);
    }
  }
  return result;
}
