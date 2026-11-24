import { publicationPath } from '../api';
import { highlightCss } from '../annotations/highlights';

export const EPUB_THEMES = ['light', 'sepia', 'dark', 'black'] as const;

export type EpubTheme = (typeof EPUB_THEMES)[number];

export function resourceUrl(publicationId: number, href: string): string {
  const [path = '', fragment] = href.split('#', 2);
  const encoded = path.split('/').map(encodeURIComponent).join('/');
  const base = publicationPath(publicationId, `/epub/${encoded}`);
  return fragment === undefined || fragment === '' ? base : `${base}#${fragment}`;
}

export function resourceHref(publicationId: number, url: string): string | null {
  const marker = publicationPath(publicationId, '/epub/');
  const pathname = new URL(url, 'http://reader.invalid').pathname;
  if (!pathname.startsWith(marker)) {
    return null;
  }
  try {
    return pathname.slice(marker.length).split('/').map(decodeURIComponent).join('/');
  } catch {
    return null;
  }
}

export function spineIndex(spine: readonly { href: string }[], href: string): number {
  const path = href.split('#', 1)[0] ?? '';
  return spine.findIndex((item) => item.href === path);
}

interface ReaderColours {
  background: string;
  text: string;
  link: string;
}

function readerCss(colours: ReaderColours, fontSize: number): string {
  return [
    `html { background: ${colours.background} !important; }`,
    `body { color: ${colours.text} !important; background: transparent !important; font-size: ${String(fontSize)}% !important; line-height: 1.6 !important; max-width: 42em; margin: 0 auto !important; padding: 2em 1.25em 4em !important; overflow-wrap: break-word; }`,
    `body * { color: inherit !important; background-color: transparent !important; }`,
    `a, a * { color: ${colours.link} !important; }`,
    'img, svg, video { max-width: 100% !important; height: auto !important; }',
    'pre { white-space: pre-wrap; }',
    '::highlight(opdsy-tts) { background-color: rgba(255, 196, 0, 0.45); color: inherit; }',
    ...highlightCss(),
  ].join('\n');
}

const STYLE_ID = 'opdsy-reader-style';

export function applyStyle(frame: HTMLIFrameElement, theme: EpubTheme, fontSize: number): void {
  const doc = frame.contentDocument;
  if (doc === null || doc.URL === 'about:blank') {
    return;
  }
  let style = doc.getElementById(STYLE_ID);
  if (style === null) {
    style = doc.createElement('style');
    style.id = STYLE_ID;
    (doc.querySelector('head') ?? doc.documentElement).append(style);
  }
  style.textContent = readerCss(themeColours(theme), fontSize);
}

function themeColours(theme: EpubTheme, root: Element = document.documentElement): ReaderColours {
  const style = getComputedStyle(root);
  const read = (name: string): string => style.getPropertyValue(`--reader-${theme}-${name}`).trim();
  return { background: read('bg'), text: read('text'), link: read('link') };
}

export function scrollFraction(element: {
  scrollTop: number;
  scrollHeight: number;
  clientHeight: number;
}): number {
  const range = element.scrollHeight - element.clientHeight;
  if (range <= 0) {
    return 1;
  }
  return Math.min(1, Math.max(0, element.scrollTop / range));
}
