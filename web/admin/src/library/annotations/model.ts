import { uuid } from '../uuid';

export const HIGHLIGHT_COLOURS = ['yellow', 'green', 'blue', 'pink', 'orange'] as const;

export type HighlightColour = (typeof HIGHLIGHT_COLOURS)[number];

const EPUB_CFI = 'http://www.idpf.org/epub/linking/cfi/epub-cfi.html';
const PAGE_FRAGMENT = 'http://tools.ietf.org/rfc/rfc3778';

const CONTEXT = 'http://www.w3.org/ns/anno.jsonld';
const URN = 'urn:uuid:';

type Json = Record<string, unknown>;

export type AnnotationKind = 'highlight' | 'bookmark';

export interface WebAnnotation {
  id: string;
  kind: AnnotationKind;
  cfi: string;
  page: number | null;
  text: string;
  colour: HighlightColour;
  note: string;
  created: string;
  modified: string;
  document: Json;
}

function isObject(value: unknown): value is Json {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function text(value: unknown): string | null {
  return typeof value === 'string' ? value : null;
}

function isColour(value: unknown): value is HighlightColour {
  return HIGHLIGHT_COLOURS.some((colour) => colour === value);
}

function selectors(target: Json): Json[] {
  const value = target.selector;
  const list: unknown[] = Array.isArray(value) ? value : [value];
  return list.filter(isObject);
}

function selectorText(
  target: Json,
  type: string,
  key: string,
  conformsTo = EPUB_CFI,
): string | null {
  const found = selectors(target).find(
    (selector) =>
      selector.type === type && (type !== 'FragmentSelector' || selector.conformsTo === conformsTo),
  );
  return found === undefined ? null : text(found[key]);
}

function pageOf(target: Json): number | null {
  const fragment = selectorText(target, 'FragmentSelector', 'value', PAGE_FRAGMENT) ?? '';
  const page = Number(/(?:^|&)page=(\d+)/.exec(fragment)?.[1]);
  return Number.isInteger(page) && page >= 1 ? page - 1 : null;
}

function bodyFields(document: Json): Pick<WebAnnotation, 'colour' | 'note'> {
  const body = isObject(document.body) ? document.body : {};
  return { colour: isColour(body.color) ? body.color : 'yellow', note: text(body.value) ?? '' };
}

function fromDocument(document: unknown): WebAnnotation | null {
  if (!isObject(document) || !isObject(document.target)) {
    return null;
  }
  const id = text(document.id);
  const cfi = selectorText(document.target, 'FragmentSelector', 'value');
  const page = cfi === null ? pageOf(document.target) : null;
  const modified = text(document.modified);
  if (id?.startsWith(URN) !== true || (cfi === null && page === null) || modified === null) {
    return null;
  }
  return {
    id: id.slice(URN.length),
    kind: document.motivation === 'bookmarking' ? 'bookmark' : 'highlight',
    cfi: cfi ?? '',
    page,
    text: selectorText(document.target, 'TextQuoteSelector', 'exact') ?? '',
    ...bodyFields(document),
    created: text(document.created) ?? modified,
    modified,
    document,
  };
}

export interface NewHighlight {
  scope: string;
  source: string;
  cfi: string;
  text: string;
  progression: number;
}

interface Anchor {
  scope: string;
  source?: string;
  fragment: Json;
  text: string;
  progression: number;
}

function newAnnotation(
  kind: AnnotationKind,
  anchor: Anchor,
  colour: HighlightColour,
): Omit<WebAnnotation, 'cfi' | 'page'> {
  const now = new Date().toISOString();
  const id = uuid();
  const selector: Json[] = [{ type: 'FragmentSelector', ...anchor.fragment }];
  if (anchor.text !== '') {
    selector.push({ type: 'TextQuoteSelector', exact: anchor.text });
  }
  selector.push({ type: 'ProgressionSelector', value: anchor.progression });
  const target: Json = { scope: anchor.scope, selector };
  if (anchor.source !== undefined) {
    target.source = anchor.source;
  }
  const document: Json = {
    '@context': CONTEXT,
    id: `${URN}${id}`,
    type: 'Annotation',
    created: now,
    target,
  };
  return {
    id,
    kind,
    text: anchor.text,
    colour,
    note: '',
    created: now,
    modified: now,
    document,
  };
}

function epubAnchor(anchor: NewHighlight): Anchor {
  return { ...anchor, fragment: { conformsTo: EPUB_CFI, value: anchor.cfi } };
}

export function createAnnotation(highlight: NewHighlight, colour: HighlightColour): WebAnnotation {
  return {
    ...newAnnotation('highlight', epubAnchor(highlight), colour),
    cfi: highlight.cfi,
    page: null,
  };
}

export function createBookmark(anchor: NewHighlight): WebAnnotation {
  return {
    ...newAnnotation('bookmark', epubAnchor(anchor), 'yellow'),
    cfi: anchor.cfi,
    page: null,
  };
}

export interface NewPageBookmark {
  scope: string;
  page: number;
  text: string;
  progression: number;
}

export function createPageBookmark(anchor: NewPageBookmark): WebAnnotation {
  const fragment = { conformsTo: PAGE_FRAGMENT, value: `page=${String(anchor.page + 1)}` };
  return {
    ...newAnnotation('bookmark', { ...anchor, fragment }, 'yellow'),
    cfi: '',
    page: anchor.page,
  };
}

export function toDocument(annotation: WebAnnotation): Json {
  if (annotation.kind === 'bookmark') {
    return { ...annotation.document, motivation: 'bookmarking', modified: annotation.modified };
  }
  const body = isObject(annotation.document.body) ? annotation.document.body : {};
  const note = annotation.note.trim();
  return {
    ...annotation.document,
    motivation: note === '' ? 'highlighting' : 'commenting',
    modified: annotation.modified,
    body: { ...body, type: 'TextualBody', value: note, color: annotation.colour },
  };
}

export function itemsOf(collection: unknown): WebAnnotation[] {
  const items = isObject(collection) && Array.isArray(collection.items) ? collection.items : [];
  return items
    .map(fromDocument)
    .filter((item): item is WebAnnotation => item !== null)
    .sort((a, b) => a.created.localeCompare(b.created));
}
