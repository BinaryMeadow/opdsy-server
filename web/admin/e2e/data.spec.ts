import { readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { expect, expectAccessible, lookupIds, signIn, test } from './support';

test('an administrator backs up, exports and imports data', async ({ page }) => {
  test.setTimeout(120_000);
  await signIn(page);
  await page.goto('/admin/data');
  await expect(page.getByRole('heading', { level: 1, name: 'Backups and data' })).toBeVisible();
  await expectAccessible(page);

  await page.getByRole('button', { name: 'Back up now' }).click();
  await expect(
    page.getByRole('status').filter({ hasText: /Backup opdsy-.+\.db created/ }),
  ).toBeVisible();
  const list = page.getByTestId('backup-list');
  await expect(list.getByRole('row')).not.toHaveCount(1);
  const name = (await list.locator('tbody tr').first().locator('code').innerText()).trim();
  const backup = await page.request.get(`/api/admin/backups/${encodeURIComponent(name)}`);
  expect(backup.ok()).toBe(true);
  expect(backup.headers()['content-type']).toBe('application/vnd.sqlite3');
  expect((await backup.text()).startsWith('SQLite format 3')).toBe(true);

  const exported = page.waitForEvent('download');
  await page.getByTestId('export-link').click();
  const download = await exported;
  expect(download.suggestedFilename()).toMatch(/^opdsy-export-\d{8}T\d{6}Z\.zip$/);
  const archive = await download.path();
  expect(readFileSync(archive, 'utf8').startsWith('PK')).toBe(true);
  const junk = join(
    resolve(import.meta.dirname, '../../..'),
    'artifacts',
    'e2e',
    'not-an-archive.zip',
  );
  writeFileSync(junk, 'not a zip');

  const chooser = page.getByLabel('Choose an export archive');
  await chooser.setInputFiles(junk);
  await page.getByRole('button', { name: 'Import archive' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
  await expectAccessible(page);

  await chooser.setInputFiles(archive);
  await page.getByRole('button', { name: 'Import archive' }).click();
  const summary = page.getByTestId('import-summary');
  await expect(summary).toBeVisible();
  await expect(summary).toContainText('Users added');
  await expect(page.getByRole('alert')).toHaveCount(0);
  await expectAccessible(page);
});

test('an administrator downloads a reading progress file', async ({ page }) => {
  await signIn(page);
  const ids = await lookupIds(page);
  await page.goto(`/admin/users/${String(ids.adminUser)}`);
  const downloading = page.waitForEvent('download');
  await page.getByTestId('progress-link').click();
  const download = await downloading;
  expect(download.suggestedFilename()).toMatch(/^opdsy-progress-.+\.json$/);
  const body = JSON.parse(readFileSync(await download.path(), 'utf8')) as {
    userName: string;
    progress: unknown[];
  };
  expect(body.userName).toBe('e2e-admin');
  expect(Array.isArray(body.progress)).toBe(true);
});
