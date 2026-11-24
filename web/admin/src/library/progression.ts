export interface Locator {
  href: string;
  type?: string;
  locations: {
    progression?: number;
    totalProgression?: number;
    position?: number;
    fragments?: string[];
  };
}

export interface ProgressionDocument {
  modified: string;
  device: { id: string; name: string };
  progression: number;
  title?: string;
  references?: string[];
  locator?: Locator;
}

export interface Position {
  progression: number;
  references?: string[];
  locator?: Locator;
}

const DEVICE_KEY = 'opdsy.web.device';

function clamp(value: number): number {
  if (!Number.isFinite(value) || value <= 0) {
    return 0;
  }
  return value >= 1 ? 1 : Math.min(1, Math.ceil(value * 1e6 - 1e-6) / 1e6);
}

type RandomSource = Pick<Crypto, 'getRandomValues'> & Partial<Pick<Crypto, 'randomUUID'>>;

function uuid(random: RandomSource): string {
  if (typeof random.randomUUID === 'function') {
    return random.randomUUID();
  }
  const bytes = Array.from(random.getRandomValues(new Uint8Array(16)));
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40;
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80;
  const hex = bytes.map((b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

export function deviceId(
  storage: Pick<Storage, 'getItem' | 'setItem'> = localStorage,
  random: RandomSource = crypto,
): string {
  const stored = storage.getItem(DEVICE_KEY);
  if (stored?.startsWith('urn:opdsy:web:') === true) {
    return stored;
  }
  const created = `urn:opdsy:web:${uuid(random)}`;
  storage.setItem(DEVICE_KEY, created);
  return created;
}

export function toDocument(
  position: Position,
  device: { id: string; name: string },
  now: Date = new Date(),
): ProgressionDocument {
  const document: ProgressionDocument = {
    modified: now.toISOString(),
    device,
    progression: clamp(position.progression),
  };
  if (position.references !== undefined && position.references.length > 0) {
    document.references = position.references;
  }
  if (position.locator !== undefined) {
    document.locator = position.locator;
  }
  return document;
}

export function comicPosition(publicationId: number, index: number, count: number): Position {
  const last = Math.max(0, count - 1);
  const page = Math.min(Math.max(0, index), last);
  let progression = page / Math.max(1, count);
  if (count > 0 && page >= last) {
    progression = 1;
  }
  return {
    progression,
    references: [`/opds/v2/publications/${String(publicationId)}/pages/${String(page)}`],
  };
}

export function comicIndex(
  document: ProgressionDocument | null,
  publicationId: number,
  count: number,
): number {
  if (document === null || count <= 0) {
    return 0;
  }
  const pattern = new RegExp(
    `/publications/${String(publicationId)}/pages/(\\d{1,9})/?(?:[?#].*)?$`,
  );
  for (const reference of document.references ?? []) {
    const match = pattern.exec(reference);
    if (match?.[1] !== undefined) {
      return Math.min(Number(match[1]), count - 1);
    }
  }
  const page = referencedPdfPage(document);
  if (page !== null) {
    return Math.min(page - 1, count - 1);
  }
  return fromProgression(document.progression, count);
}

function fromProgression(progression: number, count: number): number {
  if (!Number.isFinite(progression) || progression <= 0) {
    return 0;
  }
  return progression >= 1 ? count - 1 : Math.min(Math.floor(progression * count), count - 1);
}

function referencedPdfPage(document: ProgressionDocument): number | null {
  for (const reference of document.references ?? []) {
    const match = /#(?:.*&)?page=(\d{1,9})/.exec(reference);
    if (match?.[1] !== undefined && Number(match[1]) > 0) {
      return Number(match[1]);
    }
  }
  return null;
}

export function pdfPosition(page: number, count: number | null): Position {
  const safe = Math.max(1, page);
  const progression = count === null || count <= 0 ? 0 : (safe - 1) / count;
  return {
    progression: count !== null && safe >= count ? 1 : progression,
    references: [`#page=${String(safe)}`],
  };
}

export function pdfPage(document: ProgressionDocument | null, count: number | null): number {
  if (document === null) {
    return 1;
  }
  const page = referencedPdfPage(document);
  if (page !== null) {
    return count === null ? page : Math.min(page, count);
  }
  return count === null || count <= 0 ? 1 : fromProgression(document.progression, count) + 1;
}

export interface EpubPoint {
  index: number;
  fraction: number;
}

export interface SpineWeight {
  href: string;
  linear?: boolean;
  size?: number;
}

function spineWeights(spine: readonly SpineWeight[]): number[] {
  const sizes = spine.map((item) =>
    item.linear !== false && item.size !== undefined && item.size > 0 ? item.size : 0,
  );
  return sizes.some((size) => size > 0) ? sizes : spine.map(() => 1);
}

export function epubPosition(point: EpubPoint, spine: readonly SpineWeight[]): Position {
  const count = Math.max(1, spine.length);
  const fraction = clamp(point.fraction);
  const weights = spineWeights(spine);
  const sum = weights.reduce((a, b) => a + b, 0);
  const before = weights.slice(0, point.index).reduce((a, b) => a + b, 0);
  const total = sum > 0 ? clamp((before + fraction * (weights[point.index] ?? 0)) / sum) : 0;
  const last = weights.findLastIndex((weight) => weight > 0);
  const href = spine[point.index]?.href ?? '';
  return {
    progression: point.index >= Math.max(last, count - 1) && fraction >= 0.999 ? 1 : total,
    references: href === '' ? [] : [href],
    locator: {
      href,
      type: 'application/xhtml+xml',
      locations: { progression: fraction, totalProgression: total, position: point.index + 1 },
    },
  };
}

export function epubPoint(
  document: ProgressionDocument | null,
  spine: readonly SpineWeight[],
): EpubPoint {
  if (document === null || spine.length === 0) {
    return { index: 0, fraction: 0 };
  }
  const locator = document.locator;
  const byHref = locator === undefined ? -1 : spine.findIndex((item) => item.href === locator.href);
  if (locator !== undefined && byHref >= 0) {
    return { index: byHref, fraction: clamp(locator.locations.progression ?? 0) };
  }
  const weights = spineWeights(spine);
  const sum = weights.reduce((a, b) => a + b, 0);
  const target = clamp(document.progression) * sum;
  let start = 0;
  for (const [index, weight] of weights.entries()) {
    if (weight > 0 && (target < start + weight || index === weights.findLastIndex((w) => w > 0))) {
      return { index, fraction: clamp((target - start) / weight) };
    }
    start += weight;
  }
  return { index: 0, fraction: 0 };
}

export interface AudioPoint {
  track: number;
  time: number;
}

interface Track {
  start: number;
  duration: number;
  href: string;
}

export function audioPosition(point: AudioPoint, tracks: readonly Track[]): Position {
  const total = tracks.reduce((sum, track) => sum + track.duration, 0);
  const track = tracks[point.track];
  const absolute = (track?.start ?? 0) + Math.max(0, point.time);
  const time = Math.round(Math.max(0, point.time) * 10) / 10;
  return {
    progression: total <= 0 ? 0 : clamp(absolute / total),
    locator: {
      href: track?.href ?? '',
      locations: {
        progression: track === undefined || track.duration <= 0 ? 0 : clamp(time / track.duration),
        totalProgression: total <= 0 ? 0 : clamp(absolute / total),
        position: point.track + 1,
        fragments: [`t=${String(time)}`],
      },
    },
  };
}

function hrefPath(href: string): string {
  return href
    .replace(/^[a-z][a-z0-9+.-]*:\/\/[^/]+/i, '')
    .replace(/[?#].*$/, '')
    .replace(/\/opds\/v1\.2\//, '/opds/v2/');
}

export function audioPoint(
  document: ProgressionDocument | null,
  tracks: readonly Track[],
): AudioPoint {
  if (document === null || tracks.length === 0) {
    return { track: 0, time: 0 };
  }
  const locator = document.locator;
  const byHref =
    locator === undefined
      ? -1
      : tracks.findIndex((item) => hrefPath(item.href) === hrefPath(locator.href));
  const fragment = locator?.locations.fragments?.find((item) => item.startsWith('t='));
  if (byHref >= 0 && fragment !== undefined) {
    const time = Number(fragment.slice(2));
    return { track: byHref, time: Number.isFinite(time) ? Math.max(0, time) : 0 };
  }
  const total = tracks.reduce((sum, track) => sum + track.duration, 0);
  const absolute = clamp(document.progression) * total;
  const index = tracks.findIndex((track) => absolute < track.start + track.duration);
  const track = index < 0 ? tracks.length - 1 : index;
  return { track, time: Math.max(0, absolute - (tracks[track]?.start ?? 0)) };
}

export function parseDocument(text: string): ProgressionDocument | null {
  if (text.trim() === '') {
    return null;
  }
  try {
    const value = JSON.parse(text) as Partial<ProgressionDocument>;
    return typeof value.progression === 'number' ? (value as ProgressionDocument) : null;
  } catch {
    return null;
  }
}
