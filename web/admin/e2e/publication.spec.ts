import type { Page } from '@playwright/test';
import { ADMIN_USER } from './environment';
import {
  apiSend,
  basicAuth,
  env,
  expect,
  expectAccessible,
  lookupIds,
  signIn,
  test,
} from './support';

async function feedTitle(page: Page, id: number): Promise<string> {
  const response = await page.request.get(`/opds/v2/publications/${String(id)}`, {
    headers: basicAuth(ADMIN_USER, env.password),
  });
  expect(response.ok()).toBe(true);
  const body = (await response.json()) as { metadata: { title: string } };
  return body.metadata.title;
}

async function waitForIdle(page: Page): Promise<void> {
  await expect
    .poll(async () => {
      const response = await page.request.get('/api/admin/libraries');
      const libraries = (await response.json()) as { scanning: boolean; queued: boolean }[];
      return libraries.every((item) => !item.scanning && !item.queued);
    })
    .toBe(true);
}

test('metadata edits survive a rescan, appear in feeds and can be rolled back', async ({
  page,
}) => {
  await signIn(page);
  const ids = await lookupIds(page);
  const list = await page.request.get(
    `/api/admin/publications?libraryId=${String(ids.libraries.Fiction)}&take=1`,
  );
  const first = ((await list.json()) as { items: { id: number; title: string }[] }).items[0]!;
  const original = await feedTitle(page, first.id);

  await page.goto('/admin/publications');
  await page.getByLabel('Search by title or author').fill(first.title);
  await page
    .getByTestId('publications')
    .locator(`a[href="/admin/publications/${String(first.id)}"]`)
    .click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(first.title);

  const form = page.getByTestId('metadata-form');
  const title = form.getByLabel('Title', { exact: true });
  await title.fill('First edit');
  await form.getByRole('button', { name: 'Save metadata' }).click();
  await expect(form.getByText('Metadata saved')).toBeVisible();
  await title.fill('Second edit');
  await form.getByRole('button', { name: 'Save metadata' }).click();
  await expect(page.getByTestId('metadata-history').getByRole('listitem')).toHaveCount(2);
  expect(await feedTitle(page, first.id)).toBe('Second edit');

  await apiSend(page, 'POST', `/api/admin/libraries/${String(ids.libraries.Fiction)}/scan`);
  await waitForIdle(page);
  expect(await feedTitle(page, first.id)).toBe('Second edit');

  await page.reload();
  const history = page.getByTestId('metadata-history').getByRole('listitem');
  await expect(history).toHaveCount(2);
  await history
    .filter({ hasText: 'First edit' })
    .getByRole('button', { name: 'Restore this version' })
    .click();
  await page.getByRole('dialog').getByRole('button', { name: 'Restore this version' }).click();
  await expect(history).toHaveCount(3);
  await expect(page.getByTestId('metadata-form').getByLabel('Title', { exact: true })).toHaveValue(
    'First edit',
  );
  expect(await feedTitle(page, first.id)).toBe('First edit');

  await page.getByRole('button', { name: 'Remove all edits' }).click();
  await expect(history).toHaveCount(4);
  expect(await feedTitle(page, first.id)).toBe(original);
  await expectAccessible(page);
});
