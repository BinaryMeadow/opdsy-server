import { rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { env, expect, expectAccessible, signIn, test } from './support';

test('a scan reports deleted files as missing and unreadable files as not indexed', async ({
  page,
}) => {
  await signIn(page);
  rmSync(join(env.books, 'scratch', 'scratch-3.epub'));
  writeFileSync(join(env.books, 'scratch', 'broken.epub'), 'this is not an EPUB file');

  const latest = async (): Promise<{ id: number; completedAt: string | null } | undefined> => {
    const response = await page.request.get('/api/admin/scans');
    const status = (await response.json()) as {
      history: { id: number; completedAt: string | null }[];
    };
    return status.history[0];
  };
  const before = (await latest())?.id ?? 0;

  await page.goto('/admin/scans');
  const history = page.getByTestId('scan-history');
  await expect(history).toBeVisible();
  await page.getByRole('button', { name: 'Scan now: Scratch' }).click();
  await expect
    .poll(async () => {
      const item = await latest();
      return item !== undefined && item.id > before && item.completedAt !== null;
    })
    .toBe(true);
  await expect(history.getByRole('row').nth(1)).toContainText('Scratch');
  await expect(history.getByRole('row').nth(1)).not.toContainText('In progress');

  await page.getByRole('button', { name: 'Missing', exact: true }).click();
  await expect(page.getByTestId('files-missing')).toContainText('scratch-3.epub');
  await expect(page.getByTestId('files-missing')).toContainText('Missing since');

  await page.getByRole('button', { name: 'Not indexed', exact: true }).click();
  await expect(page.getByTestId('files-unindexed')).toContainText('broken.epub');

  await page.getByRole('button', { name: 'Out of date', exact: true }).click();
  await expect(page.getByTestId('files-stale-empty')).toBeVisible();
  await expectAccessible(page);
});
