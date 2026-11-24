const ESCAPED = /[\^[\](),;=]/g;
const STEP = /^\/(\d+)(?:\[((?:\^.|[^\]])*)\])?(?::(\d+))?/;

interface Step {
  index: number;
  id?: string;
  offset?: number;
}

interface Position {
  node: Node;
  offset: number;
}

export interface EpubLocation {
  spine: number;
  range: Range;
}

function isText(node: Node): node is CharacterData {
  return node.nodeType === Node.TEXT_NODE || node.nodeType === Node.CDATA_SECTION_NODE;
}

function isElement(node: Node): node is Element {
  return node.nodeType === Node.ELEMENT_NODE;
}

function stepIndex(node: Node): number {
  let elements = 0;
  for (const child of Array.from(node.parentNode?.childNodes ?? [])) {
    if (isElement(child)) {
      elements += 1;
    }
    if (child === node) {
      return isElement(child) ? elements * 2 : elements * 2 + 1;
    }
  }
  return -1;
}

function chunkOffset(node: Node, offset: number): number {
  let total = offset;
  let sibling = node.previousSibling;
  while (sibling !== null && !isElement(sibling)) {
    if (isText(sibling)) {
      total += sibling.length;
    }
    sibling = sibling.previousSibling;
  }
  return total;
}

function textPosition(node: Node, offset: number): Position {
  if (!isElement(node)) {
    return { node, offset };
  }
  const child = node.childNodes[offset];
  if (child !== undefined && isText(child)) {
    return { node: child, offset: 0 };
  }
  const previous = node.childNodes[offset - 1];
  if (previous !== undefined && isText(previous)) {
    return { node: previous, offset: previous.length };
  }
  return { node: child ?? node, offset: 0 };
}

function steps(start: Position): Step[] {
  const { node, offset } = textPosition(start.node, start.offset);
  const root: Node | null = node.ownerDocument?.documentElement ?? null;
  const path: Step[] = [];
  let current: Node = node;
  while (current !== root && current.parentNode !== null) {
    const step: Step = { index: stepIndex(current) };
    if (isElement(current) && current.id !== '') {
      step.id = current.id;
    }
    if (current === node && isText(node)) {
      step.offset = chunkOffset(node, offset);
    }
    path.unshift(step);
    current = current.parentNode;
  }
  return path;
}

function format(path: readonly Step[]): string {
  return path
    .map(({ index, id, offset }) => {
      const assertion = id === undefined ? '' : `[${id.replace(ESCAPED, '^$&')}]`;
      const character = offset !== undefined && index % 2 === 1 ? `:${String(offset)}` : '';
      return `/${String(index)}${assertion}${character}`;
    })
    .join('');
}

function sharedLength(from: readonly Step[], to: readonly Step[]): number {
  let shared = 0;
  while (shared < Math.min(from.length, to.length)) {
    const a = from[shared];
    const b = to[shared];
    if (a?.index !== b?.index || (a?.offset ?? 0) !== 0 || (b?.offset ?? 0) !== 0) {
      break;
    }
    shared += 1;
  }
  return shared;
}

export function rangeToCfi(range: Range, spine: number): string {
  const from = steps({ node: range.startContainer, offset: range.startOffset });
  const base = `epubcfi(/6/${String((spine + 1) * 2)}!`;
  if (range.collapsed) {
    return `${base}${format(from)})`;
  }
  const to = steps({ node: range.endContainer, offset: range.endOffset });
  const shared = sharedLength(from, to);
  return `${base}${format(from.slice(0, shared))},${format(from.slice(shared))},${format(to.slice(shared))})`;
}

function splitUnescaped(text: string, separator: string): string[] {
  const parts: string[] = [];
  let current = '';
  for (let i = 0; i < text.length; i += 1) {
    const char = text.charAt(i);
    if (char === '^') {
      current += char + text.charAt(i + 1);
      i += 1;
    } else if (char === separator) {
      parts.push(current);
      current = '';
    } else {
      current += char;
    }
  }
  parts.push(current);
  return parts;
}

function parseSteps(text: string): Step[] | null {
  const path: Step[] = [];
  let rest = text;
  while (rest !== '') {
    const match = STEP.exec(rest);
    if (match === null) {
      return null;
    }
    const [whole, index = '0', id, offset] = match;
    const step: Step = { index: Number(index) };
    if (id !== undefined) {
      step.id = (id.split(';', 1)[0] ?? '').replace(/\^(.)/g, '$1');
    }
    if (offset !== undefined) {
      step.offset = Number(offset);
    }
    path.push(step);
    rest = rest.slice(whole.length);
  }
  return path;
}

function childAt(parent: Node, index: number): Node | CharacterData[] | null {
  let elements = 0;
  const chunk: CharacterData[] = [];
  for (const child of Array.from(parent.childNodes)) {
    if (isElement(child)) {
      elements += 1;
      if (elements * 2 === index) {
        return child;
      }
    } else if (isText(child) && elements * 2 + 1 === index) {
      chunk.push(child);
    }
  }
  return chunk.length > 0 ? chunk : null;
}

function inChunk(chunk: readonly CharacterData[], offset: number): Position | null {
  let remaining = offset;
  for (const text of chunk) {
    if (remaining <= text.length) {
      return { node: text, offset: remaining };
    }
    remaining -= text.length;
  }
  const last = chunk[chunk.length - 1];
  return last === undefined ? null : { node: last, offset: last.length };
}

function locate(doc: Document, path: readonly Step[]): Position | null {
  let node: Node = doc.documentElement;
  for (const [position, step] of path.entries()) {
    const found = childAt(node, step.index);
    if (Array.isArray(found)) {
      return inChunk(found, step.offset ?? 0);
    }
    if (found === null) {
      return position === path.length - 1
        ? { node, offset: step.index === 0 ? 0 : node.childNodes.length }
        : null;
    }
    node = found;
  }
  return { node, offset: 0 };
}

export function cfiSpine(cfi: string): number | null {
  const match = /^epubcfi\(\/6\/(\d+)/.exec(cfi);
  return match === null ? null : Number(match[1]) / 2 - 1;
}

export function cfiToRange(doc: Document, cfi: string): EpubLocation | null {
  const inner = /^epubcfi\((.*)\)$/s.exec(cfi)?.[1];
  const spine = cfiSpine(cfi);
  if (inner === undefined || spine === null) {
    return null;
  }
  const [parent = '', start = '', end = start] = splitUnescaped(inner, ',');
  const local = splitUnescaped(parent, '!')[1] ?? '';
  const parentSteps = parseSteps(local);
  const startSteps = parseSteps(start);
  const endSteps = parseSteps(end);
  if (parentSteps === null || startSteps === null || endSteps === null) {
    return null;
  }
  const from = locate(doc, [...parentSteps, ...startSteps]);
  const to = locate(doc, [...parentSteps, ...endSteps]);
  if (from === null || to === null) {
    return null;
  }
  const range = doc.createRange();
  try {
    range.setStart(from.node, from.offset);
    range.setEnd(to.node, to.offset);
  } catch {
    return null;
  }
  return { spine, range };
}
