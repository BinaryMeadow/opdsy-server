import { antiforgeryHeader, ApiError } from './client';

export type UploadState = 'Imported' | 'Pending' | 'Rejected';

export interface UploadFileResult {
  fileName: string;
  state: UploadState;
  storedAs: string | null;
  target: string | null;
  error: string | null;
}

export interface UploadResult {
  libraryId: number;
  batchId: number | null;
  imported: number;
  pending: number;
  rejected: number;
  files: UploadFileResult[];
}

function problemDetail(text: string): string | undefined {
  try {
    const body = JSON.parse(text) as { detail?: string; title?: string };
    return body.detail ?? body.title;
  } catch {
    return undefined;
  }
}

export async function uploadFile(
  libraryId: number,
  file: File,
  onProgress: (fraction: number) => void,
  signal?: AbortSignal,
): Promise<UploadResult> {
  const headers = await antiforgeryHeader();
  return new Promise((resolve, reject) => {
    const request = new XMLHttpRequest();
    request.open('POST', `/api/admin/libraries/${String(libraryId)}/uploads`);
    request.withCredentials = true;
    request.setRequestHeader('Accept', 'application/json');
    for (const [name, value] of Object.entries(headers)) {
      request.setRequestHeader(name, value);
    }
    request.upload.addEventListener('progress', (event) => {
      if (event.lengthComputable && event.total > 0) {
        onProgress(event.loaded / event.total);
      }
    });
    request.addEventListener('load', () => {
      if (request.status >= 200 && request.status < 300) {
        resolve(JSON.parse(request.responseText) as UploadResult);
      } else {
        reject(new ApiError(request.status, problemDetail(request.responseText)));
      }
    });
    request.addEventListener('error', () => {
      reject(new ApiError(0));
    });
    request.addEventListener('abort', () => {
      reject(new ApiError(0));
    });
    signal?.addEventListener('abort', () => {
      request.abort();
    });
    const form = new FormData();
    form.append('files', file, file.name);
    request.send(form);
  });
}
