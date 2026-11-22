const MAX_SELECTION = 120;
const INVISIBLE = /\u00AD|\u200B|\u200C|\u200D|\uFEFF/g;
const EDGE =
  /^[\s"'“”‘’«»(){}[\]<>.,;:!?¿¡…\u2013\u2014-]+|[\s"'“”‘’«»(){}[\]<>.,;:!?¿¡…\u2013\u2014-]+$/g;
const WORD = /^\p{L}[\p{L}\p{M}'’-]*$/u;

export interface SelectedText {
  word: string;
  phrase: string | null;
}

function words(text: string): string[] {
  return text.replace(INVISIBLE, '').replace(EDGE, '').split(/\s+/).filter(Boolean);
}

export function extractSelection(text: string): SelectedText | null {
  if (text.trim() === '' || text.length > MAX_SELECTION) {
    return null;
  }
  const parts = words(text).map((part) => part.replace(EDGE, ''));
  if (parts.length === 0 || parts.length > 4 || !parts.every((part) => WORD.test(part))) {
    return null;
  }
  const [first] = parts;
  if (first === undefined) {
    return null;
  }
  return { word: first, phrase: parts.length > 1 ? parts.join(' ') : null };
}
