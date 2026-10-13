export const ADMIN_USER = 'e2e-admin';
export const RELEASE_PATH = '/releases/latest';
export const DISABLED_RELEASE_PATH = '/disabled/releases/latest';

export interface E2eEnvironment {
  main: string;
  wizard: string;
  feed: string;
  password: string;
  books: string;
}

export function environment(): E2eEnvironment {
  const raw = process.env.OPDSY_E2E;
  if (raw === undefined) {
    throw new Error('The e2e global setup did not run.');
  }
  return JSON.parse(raw) as E2eEnvironment;
}
