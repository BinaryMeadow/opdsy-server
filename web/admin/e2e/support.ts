import AxeBuilder from '@axe-core/playwright';
import type { APIResponse, Page } from '@playwright/test';
import { expect, test as base } from '@playwright/test';
import { join, resolve } from 'node:path';
import { ADMIN_USER, environment } from './environment';

export const env = environment();
export const SCREENSHOTS = join(
  resolve(import.meta.dirname, '../../..'),
  'artifacts',
  'admin-screenshots',
);
export const WIDTHS = [320, 768, 1280] as const;

export const test = base.extend({
  baseURL: env.main,
});

export { expect };

export interface Preferences {
  theme?: 'dark' | 'light' | 'system';
  locale?: string | null;
  accent?: string;
}

export async function applyPreferences(page: Page, preferences: Preferences): Promise<void> {
  const state = { theme: 'dark', accent: 'violet', locale: 'en-GB', ...preferences };
  await page.addInitScript((value) => {
    localStorage.setItem('opdsy-admin-preferences', JSON.stringify({ state: value, version: 0 }));
  }, state);
}

async function antiforgeryHeaders(page: Page): Promise<Record<string, string>> {
  const response = await page.request.get('/api/antiforgery');
  const token = (await response.json()) as { token: string; headerName: string };
  return { [token.headerName]: token.token };
}

export async function apiSend(
  page: Page,
  method: 'POST' | 'PUT' | 'DELETE',
  path: string,
  data?: unknown,
): Promise<APIResponse> {
  const headers = await antiforgeryHeaders(page);
  const response = await page.request.fetch(path, { method, headers, data });
  expect(response.ok(), `${method} ${path}`).toBe(true);
  return response;
}

export async function signIn(
  page: Page,
  userName = ADMIN_USER,
  password = env.password,
): Promise<void> {
  await apiSend(page, 'POST', '/api/session', { userName, password });
}

export async function expectAccessible(page: Page): Promise<void> {
  await page.evaluate(() =>
    Promise.all(
      document
        .getAnimations()
        .filter((animation) => animation.effect?.getComputedTiming().endTime !== Infinity)
        .map((animation) => animation.finished.catch(() => undefined)),
    ),
  );
  const results = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    .analyze();
  const serious = results.violations
    .filter((violation) => violation.impact === 'serious' || violation.impact === 'critical')
    .map((violation) => ({
      id: violation.id,
      impact: violation.impact,
      targets: violation.nodes.map((node) => node.target.join(' ')),
    }));
  expect(serious).toEqual([]);
}

export async function screenshot(page: Page, name: string): Promise<void> {
  await page.screenshot({ path: join(SCREENSHOTS, `${name}.png`), fullPage: true });
}

export function basicAuth(userName: string, password: string): Record<string, string> {
  return { authorization: `Basic ${btoa(`${userName}:${password}`)}` };
}

export async function feedRequests(): Promise<Record<string, number>> {
  const response = await fetch(`${env.feed}/__requests`);
  return (await response.json()) as Record<string, number>;
}

export async function settle(page: Page): Promise<void> {
  await expect(page.locator('h1')).toBeVisible();
  await expect(page.getByTestId('loading')).toHaveCount(0);
  await page.waitForLoadState('networkidle');
}

export interface Ids {
  libraries: Record<string, number>;
  publication: number;
  adminUser: number;
}

export async function lookupIds(page: Page): Promise<Ids> {
  const libraries = (await (await page.request.get('/api/admin/libraries')).json()) as {
    id: number;
    name: string;
  }[];
  const publications = (await (
    await page.request.get('/api/admin/publications?take=1')
  ).json()) as { items: { id: number }[] };
  const users = (await (await page.request.get('/api/admin/users')).json()) as {
    id: number;
    userName: string;
  }[];
  return {
    libraries: Object.fromEntries(libraries.map((item) => [item.name, item.id])),
    publication: publications.items[0]?.id ?? 0,
    adminUser: users.find((user) => user.userName === ADMIN_USER)?.id ?? 0,
  };
}
