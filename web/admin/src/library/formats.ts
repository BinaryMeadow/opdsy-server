const LABELS: Record<string, string> = {
  'application/epub+zip': 'EPUB',
  'application/pdf': 'PDF',
  'application/x-mobipocket-ebook': 'MOBI',
  'application/vnd.amazon.ebook': 'AZW3',
  'application/x-fictionbook+xml': 'FB2',
  'application/vnd.comicbook+zip': 'CBZ',
  'application/vnd.comicbook-rar': 'CBR',
  'application/x-cb7': 'CB7',
  'application/x-cbt': 'CBT',
  'text/markdown': 'MD',
  'text/plain': 'TXT',
  'audio/mpeg': 'MP3',
  'audio/mp4': 'M4B',
  'audio/aac': 'AAC',
  'audio/flac': 'FLAC',
  'audio/ogg': 'OGG',
  'audio/wav': 'WAV',
};

export function formatLabel(mediaType: string): string {
  return LABELS[mediaType.toLowerCase()] ?? mediaType.split('/').pop()?.toUpperCase() ?? mediaType;
}

export function formatLabels(mediaTypes: readonly string[]): string {
  return [...new Set(mediaTypes.map(formatLabel))].join(', ');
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
