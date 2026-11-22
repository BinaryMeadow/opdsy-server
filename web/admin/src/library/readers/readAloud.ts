export interface TextSegment {
  node: Text;
  start: number;
}

export interface TextMap {
  text: string;
  segments: TextSegment[];
}

export interface Chunk {
  start: number;
  end: number;
}

const SKIP = new Set(['SCRIPT', 'STYLE', 'NOSCRIPT', 'TEMPLATE', 'RT']);
const BLOCK =
  /^(P|DIV|LI|H[1-6]|BLOCKQUOTE|SECTION|ARTICLE|TD|TH|DT|DD|FIGCAPTION|PRE|TR|BR|HR|ASIDE|HEADER|FOOTER)$/;

function blockOf(node: Node): Element | null {
  let current = node.parentElement;
  while (current !== null && !BLOCK.test(current.tagName.toUpperCase())) {
    current = current.parentElement;
  }
  return current;
}

export function collectText(root: Element): TextMap {
  const doc = root.ownerDocument;
  const walker = doc.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
    acceptNode: (node) =>
      node.parentElement !== null && SKIP.has(node.parentElement.tagName.toUpperCase())
        ? NodeFilter.FILTER_REJECT
        : NodeFilter.FILTER_ACCEPT,
  });
  const segments: TextSegment[] = [];
  let text = '';
  let block: Element | null = null;
  for (let node = walker.nextNode(); node !== null; node = walker.nextNode()) {
    const value = node.nodeValue ?? '';
    if (value === '') {
      continue;
    }
    const current = blockOf(node);
    if (text !== '' && current !== block && !/\s$/.test(text)) {
      text += '\n';
    }
    block = current;
    segments.push({ node: node as Text, start: text.length });
    text += value;
  }
  return { text, segments };
}

function splitLong(text: string, start: number, end: number, max: number): Chunk[] {
  const chunks: Chunk[] = [];
  let from = start;
  while (end - from > max) {
    const space = text.lastIndexOf(' ', from + max);
    const cut = space > from ? space + 1 : from + max;
    chunks.push({ start: from, end: cut });
    from = cut;
  }
  chunks.push({ start: from, end });
  return chunks;
}

export function chunkText(text: string, max = 240): Chunk[] {
  const sentences = [...text.matchAll(/[^.!?…\n]+(?:[.!?…]+["'”’)\]]*)?\s*|\n+/g)];
  const chunks: Chunk[] = [];
  let current: Chunk | null = null;
  for (const match of sentences) {
    const start = match.index;
    const end = start + match[0].length;
    if (match[0].trim() === '') {
      if (current !== null) {
        current.end = end;
      }
      continue;
    }
    if (current !== null && end - current.start <= max) {
      current.end = end;
      continue;
    }
    if (current !== null) {
      chunks.push(current);
    }
    const pieces = splitLong(text, start, end, max);
    current = pieces.pop() ?? null;
    chunks.push(...pieces);
  }
  if (current !== null) {
    chunks.push(current);
  }
  return chunks.filter((chunk) => text.slice(chunk.start, chunk.end).trim() !== '');
}

function locate(map: TextMap, offset: number): { node: Text; offset: number } | null {
  const { segments } = map;
  let low = 0;
  let high = segments.length - 1;
  let found = -1;
  while (low <= high) {
    const mid = (low + high) >> 1;
    const segment = segments[mid];
    if (segment !== undefined && segment.start <= offset) {
      found = mid;
      low = mid + 1;
    } else {
      high = mid - 1;
    }
  }
  const segment = segments[found];
  if (segment === undefined) {
    return null;
  }
  const length = segment.node.nodeValue?.length ?? 0;
  return { node: segment.node, offset: Math.min(length, Math.max(0, offset - segment.start)) };
}

export function rangeFor(map: TextMap, start: number, end: number): Range | null {
  const from = locate(map, start);
  const to = locate(map, Math.max(start, end));
  if (from === null || to === null) {
    return null;
  }
  const range = from.node.ownerDocument.createRange();
  range.setStart(from.node, from.offset);
  range.setEnd(to.node, to.offset);
  return range;
}

export function wordLength(text: string, offset: number): number {
  const match = /^[\p{L}\p{M}\p{N}'’-]+/u.exec(text.slice(offset));
  return match === null ? 1 : match[0].length;
}

export function firstVisible(map: TextMap, viewportHeight: number): number {
  for (const segment of map.segments) {
    const range = segment.node.ownerDocument.createRange();
    range.selectNodeContents(segment.node);
    const rect = range.getBoundingClientRect();
    if (
      rect.bottom > 0 &&
      rect.top < viewportHeight &&
      (segment.node.nodeValue ?? '').trim() !== ''
    ) {
      return segment.start;
    }
  }
  return 0;
}
