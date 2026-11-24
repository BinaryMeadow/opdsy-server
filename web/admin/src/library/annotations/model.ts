export const HIGHLIGHT_COLOURS = ['yellow', 'green', 'blue', 'pink', 'orange'] as const;

export type HighlightColour = (typeof HIGHLIGHT_COLOURS)[number];

const EPUB_CFI = 'http://www.idpf.org/epub/linking/cfi/epub-cfi.html';

const CONTEXT = 'http://www.w3.org/ns/anno.jsonld';
const URN = 'urn:uuid:';

type Json = Record<string, unknown>;

export interface WebAnnotation {
  id: string;
  cfi: string;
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

function selectorText(target: Json, type: string, key: string): string | null {
  const found = selectors(target).find(
    (selector) =>
      selector.type === type && (type !== 'FragmentSelector' || selector.conformsTo === EPUB_CFI),
  );
  return found === undefined ? null : text(found[key]);
}

function fromDocument(document: unknown): WebAnnotation | null {
  if (!isObject(document) || !isObject(document.target) || document.motivation === 'bookmarking') {
    return null;
  }
  const id = text(document.id);
  const cfi = selectorText(document.target, 'FragmentSelector', 'value');
  const modified = text(document.modified);
  if (id?.startsWith(URN) !== true || cfi === null || modified === null) {
    return null;
  }
  const body = isObject(document.body) ? document.body : {};
  return {
    id: id.slice(URN.length),
    cfi,
    text: selectorText(document.target, 'TextQuoteSelector', 'exact') ?? '',
    colour: isColour(body.color) ? body.color : 'yellow',
    note: text(body.value) ?? '',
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

export function createAnnotation(highlight: NewHighlight, colour: HighlightColour): WebAnnotation {
  const now = new Date().toISOString();
  const id = crypto.randomUUID();
  const document: Json = {
    '@context': CONTEXT,
    id: `${URN}${id}`,
    type: 'Annotation',
    created: now,
    target: {
      source: highlight.source,
      scope: highlight.scope,
      selector: [
        { type: 'FragmentSelector', conformsTo: EPUB_CFI, value: highlight.cfi },
        { type: 'TextQuoteSelector', exact: highlight.text },
        { type: 'ProgressionSelector', value: highlight.progression },
      ],
    },
  };
  return {
    id,
    cfi: highlight.cfi,
    text: highlight.text,
    colour,
    note: '',
    created: now,
    modified: now,
    document,
  };
}

export function toDocument(annotation: WebAnnotation): Json {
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
