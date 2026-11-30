import type { Page } from '@playwright/test';
import { basicAuth, expect, expectAccessible, lookupIds, signIn, test } from './support';

const READER = 'e2e-reader';
const READER_PASSWORD = 'reader password for e2e';

async function status(page: Page, path: string, password: string): Promise<number> {
  const response = await page.request.get(path, {
    headers: basicAuth(READER, password),
    failOnStatusCode: false,
  });
  return response.status();
}

test('readers can be created, restricted per library and given revocable app passwords', async ({
  page,
}) => {
  await signIn(page);
  const ids = await lookupIds(page);
  const feed = `/opds/v2/libraries/${String(ids.libraries['Non-fiction'])}`;

  await page.goto('/admin/users');
  await page.getByLabel('User name', { exact: true }).fill(READER);
  await page.getByLabel('Role', { exact: true }).selectOption('reader');
  await page.getByLabel('New password', { exact: true }).fill(READER_PASSWORD);
  await page.getByLabel('Confirm password', { exact: true }).fill(READER_PASSWORD);
  await page.getByRole('button', { name: 'Create user' }).click();
  await expect(page.getByText('User created')).toBeVisible();
  await expect(page.getByRole('table')).toContainText(READER);
  await expectAccessible(page);
  expect(await status(page, feed, READER_PASSWORD)).toBe(200);

  await page.goto(`/admin/libraries/${String(ids.libraries['Non-fiction'])}`);
  await page.getByLabel('Only selected users', { exact: true }).check();
  await expect(page.getByLabel(READER, { exact: true })).not.toBeChecked();
  await page.getByRole('button', { name: 'Save access' }).click();
  await expect(page.getByText('Changes saved')).toBeVisible();
  expect(await status(page, feed, READER_PASSWORD)).not.toBe(200);

  await page.getByLabel(READER, { exact: true }).check();
  await page.getByRole('button', { name: 'Save access' }).click();
  await expect.poll(() => status(page, feed, READER_PASSWORD)).toBe(200);
  await page.getByLabel('Only selected users', { exact: true }).uncheck();
  await page.getByRole('button', { name: 'Save access' }).click();
  await expect(page.getByText('Changes saved')).toBeVisible();

  await page.goto('/admin/users');
  await page.getByRole('link', { name: READER }).click();
  await expect(page.getByRole('heading', { level: 1, name: READER })).toBeVisible();
  await page.getByLabel('Name', { exact: true }).fill('Phone');
  await page.getByRole('button', { name: 'Create app password' }).click();
  const created = page.getByTestId('app-password-created');
  await expect(created).toContainText('App password for Phone created');
  const appPassword = (await created.locator('code').textContent()) ?? '';
  expect(appPassword.length).toBeGreaterThan(10);
  expect(await status(page, '/opds/v2', appPassword)).toBe(200);
  await expectAccessible(page);

  await page.getByRole('button', { name: 'Revoke Phone' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Revoke' }).click();
  await expect(page.getByRole('table').getByText('Revoked')).toBeVisible();
  expect(await status(page, '/opds/v2', appPassword)).toBe(401);
});
