import type { UploadFileResult } from '../api/uploads';

export type QueueState = 'waiting' | 'uploading' | 'done' | 'failed';

export interface QueueItem {
  id: number;
  file: File;
  progress: number;
  state: QueueState;
  result: UploadFileResult | null;
  error: string | null;
}

export function isManaged(library: {
  mode: string;
  template: string | null;
  incoming: string | null;
}): boolean {
  return library.mode !== 'Filesystem' && library.template !== null && library.incoming !== null;
}

export function summarise(items: readonly QueueItem[]): Record<string, number> {
  const counts: Record<string, number> = { Imported: 0, Pending: 0, Rejected: 0, failed: 0 };
  for (const item of items) {
    const key = item.result?.state ?? (item.state === 'failed' ? 'failed' : null);
    if (key !== null) {
      counts[key] = (counts[key] ?? 0) + 1;
    }
  }
  return counts;
}
