export class ApiError extends Error {
  readonly status: number;
  readonly detail: string | undefined;
  readonly errors: readonly string[];
  readonly title: string | undefined;

  constructor(status: number, detail?: string, errors?: readonly string[], title?: string) {
    super(detail ?? `HTTP ${String(status)}`);
    this.name = 'ApiError';
    this.status = status;
    this.detail = detail;
    this.errors = errors ?? [];
    this.title = title;
  }
}

interface AntiforgeryToken {
  token: string;
  headerName: string;
}

interface ProblemBody {
  detail?: string;
  title?: string;
  errors?: string[] | Record<string, string[]>;
}

type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';

let antiforgery: Promise<AntiforgeryToken> | undefined;
let unauthorisedHandler: (() => void) | undefined;

export function onUnauthorised(handler: () => void): void {
  unauthorisedHandler = handler;
}

export function resetAntiforgery(): void {
  antiforgery = undefined;
}

async function fetchAntiforgery(): Promise<AntiforgeryToken> {
  const response = await fetch('/api/antiforgery', {
    credentials: 'same-origin',
    cache: 'no-store',
  });
  if (!response.ok) {
    throw await toError(response);
  }
  return (await response.json()) as AntiforgeryToken;
}

function getAntiforgery(): Promise<AntiforgeryToken> {
  antiforgery ??= fetchAntiforgery().catch((error: unknown) => {
    antiforgery = undefined;
    throw error;
  });
  return antiforgery;
}

export async function antiforgeryHeader(): Promise<Record<string, string>> {
  const token = await getAntiforgery();
  return { [token.headerName]: token.token };
}

async function toError(response: Response): Promise<ApiError> {
  let body: ProblemBody | undefined;
  try {
    body = (await response.json()) as ProblemBody;
  } catch {
    body = undefined;
  }
  const errors = body?.errors;
  const list = Array.isArray(errors) ? errors : Object.values(errors ?? {}).flat();
  return new ApiError(response.status, body?.detail ?? body?.title, list, body?.title);
}

interface RequestOptions {
  body?: unknown;
  raw?: Blob;
  quietUnauthorised?: boolean;
}

export async function request<T>(
  method: Method,
  path: string,
  options: RequestOptions = {},
): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (method !== 'GET') {
    const token = await getAntiforgery();
    headers[token.headerName] = token.token;
  }
  let body: BodyInit | undefined;
  if (options.raw !== undefined) {
    body = options.raw;
    headers['Content-Type'] = options.raw.type || 'application/octet-stream';
  } else if (options.body !== undefined) {
    body = JSON.stringify(options.body);
    headers['Content-Type'] = 'application/json';
  }
  const response = await fetch(path, {
    method,
    headers,
    body: body ?? null,
    credentials: 'same-origin',
    cache: 'no-store',
  });
  if (response.status === 401 && options.quietUnauthorised !== true) {
    unauthorisedHandler?.();
  }
  if (!response.ok) {
    throw await toError(response);
  }
  if (response.status === 204 || response.headers.get('Content-Length') === '0') {
    return undefined as T;
  }
  const type = response.headers.get('Content-Type') ?? '';
  if (!type.includes('json')) {
    return undefined as T;
  }
  return (await response.json()) as T;
}

export const api = {
  get: <T>(path: string): Promise<T> => request<T>('GET', path),
  post: <T>(path: string, body?: unknown): Promise<T> =>
    request<T>('POST', path, { body: body ?? {} }),
  put: <T>(path: string, body?: unknown): Promise<T> =>
    request<T>('PUT', path, { body: body ?? {} }),
  patch: <T>(path: string, body: unknown): Promise<T> => request<T>('PATCH', path, { body }),
  delete: <T>(path: string): Promise<T> => request<T>('DELETE', path),
};
