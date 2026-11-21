import type { UploadFileResult } from '../api/uploads';
import type { LibraryKind } from '../api/types';

export type QueueState = 'waiting' | 'uploading' | 'done' | 'failed';

export interface QueueItem {
  id: number;
  file: File;
  progress: number;
  state: QueueState;
  result: UploadFileResult | null;
  error: string | null;
}

const KIND_EXTENSIONS: Record<Exclude<LibraryKind, 'Mixed'>, readonly string[]> = {
  Books: ['epub', 'mobi', 'azw', 'azw3', 'pdf', 'txt', 'md', 'markdown'],
  Comics: ['cbz', 'cbr', 'cb7', 'cbt', 'pdf'],
  Audiobooks: ['m4b', 'm4a', 'mp3', 'ogg', 'opus', 'flac', 'aac', 'wav'],
  Pdfs: ['pdf'],
};

const PATTERN = /^(?:\*\*\/)?\*\.([a-z0-9]+)$/i;

export function acceptedExtensions(library: {
  kind: LibraryKind;
  include: readonly string[];
}): readonly string[] {
  if (library.include.length > 0) {
    const extensions = library.include.map((pattern) => PATTERN.exec(pattern)?.[1]?.toLowerCase());
    const known = extensions.filter((extension) => extension !== undefined);
    return known.length === extensions.length ? [...new Set(known)] : [];
  }
  if (library.kind === 'Mixed') {
    return [...new Set(Object.values(KIND_EXTENSIONS).flat())];
  }
  return KIND_EXTENSIONS[library.kind];
}

export function summarise(items: readonly QueueItem[]): Record<string, number> {
  const counts: Record<string, number> = { Imported: 0, Rejected: 0, failed: 0 };
  for (const item of items) {
    const key = item.result?.state ?? (item.state === 'failed' ? 'failed' : null);
    if (key !== null) {
      counts[key] = (counts[key] ?? 0) + 1;
    }
  }
  return counts;
}
