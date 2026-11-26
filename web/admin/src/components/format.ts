import { i18n } from '../i18n';

export function cx(...names: (string | false | null | undefined)[]): string {
  return names
    .filter((name): name is string => typeof name === 'string' && name.length > 0)
    .join(' ');
}

function formatWith(value: string | null | undefined, options: Intl.DateTimeFormatOptions): string {
  if (value === null || value === undefined) {
    return '';
  }
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return value;
  }
  return new Intl.DateTimeFormat(i18n.language, options).format(date);
}

export function formatDateTime(value: string | null | undefined): string {
  return formatWith(value, { dateStyle: 'medium', timeStyle: 'short' });
}

export function formatNumber(value: number): string {
  return new Intl.NumberFormat(i18n.language).format(value);
}

const UNITS = ['byte', 'kilobyte', 'megabyte', 'gigabyte', 'terabyte'] as const;

export function formatRating(rating: { value: number; count?: number | null }): string {
  const value = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 1 }).format(
    rating.value,
  );
  return rating.count ? `${value} / 5 (${formatNumber(rating.count)})` : `${value} / 5`;
}

export function formatBytes(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '';
  }
  let size = value;
  let unit = 0;
  while (size >= 1024 && unit < UNITS.length - 1) {
    size /= 1024;
    unit += 1;
  }
  return new Intl.NumberFormat(i18n.language, {
    style: 'unit',
    unit: UNITS[unit] ?? 'byte',
    unitDisplay: 'short',
    maximumFractionDigits: unit === 0 ? 0 : 1,
  }).format(size);
}

export function formatDate(value: string | null | undefined): string {
  return formatWith(value, { dateStyle: 'medium' });
}

export function formatDuration(seconds: number | null | undefined): string {
  if (seconds === null || seconds === undefined || !Number.isFinite(seconds) || seconds < 0) {
    return '';
  }
  const total = Math.floor(seconds);
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const rest = String(total % 60).padStart(2, '0');
  return hours > 0
    ? `${String(hours)}:${String(minutes).padStart(2, '0')}:${rest}`
    : `${String(minutes)}:${rest}`;
}

export function plainText(value: string | null): string[] {
  if (value === null || value.trim() === '') {
    return [];
  }
  const html = new DOMParser().parseFromString(
    value.replace(/<(br|\/p|\/div|\/li)\b[^>]*>/gi, '$&\n'),
    'text/html',
  );
  return html.body.textContent
    .split(/\n\s*\n|\n/)
    .map((line) => line.replace(/\s+/g, ' ').trim())
    .filter((line) => line !== '');
}
