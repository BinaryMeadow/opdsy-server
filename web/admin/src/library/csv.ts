import type { WebCard } from './types';

export const CSV_COLUMNS = [
  'id',
  'title',
  'authors',
  'series',
  'seriesPosition',
  'formats',
  'language',
  'published',
  'added',
  'progress',
] as const;

type Column = (typeof CSV_COLUMNS)[number];

function cell(value: string): string {
  const guarded = /^[=+\-@\t\r]/.test(value) ? `'${value}` : value;
  return /[",\r\n]/.test(guarded) ? `"${guarded.replaceAll('"', '""')}"` : guarded;
}

const VALUES: Record<Column, (card: WebCard) => string> = {
  id: (card) => String(card.id),
  title: (card) => card.title,
  authors: (card) => card.authors.map((author) => author.name).join('; '),
  series: (card) => card.series?.name ?? '',
  seriesPosition: (card) => (card.seriesPosition === null ? '' : String(card.seriesPosition)),
  formats: (card) => card.formats.join('; '),
  language: (card) => card.language ?? '',
  published: (card) => card.published ?? '',
  added: (card) => card.added,
  progress: (card) =>
    card.progress === null ? '' : String(Math.round(card.progress.progression * 100)),
};

export function toCsv(cards: readonly WebCard[], headings: Record<Column, string>): string {
  const lines = [CSV_COLUMNS.map((column) => cell(headings[column])).join(',')];
  for (const card of cards) {
    lines.push(CSV_COLUMNS.map((column) => cell(VALUES[column](card))).join(','));
  }
  return `\uFEFF${lines.join('\r\n')}\r\n`;
}

export function downloadCsv(name: string, csv: string): void {
  const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => {
    URL.revokeObjectURL(url);
  }, 1000);
}
