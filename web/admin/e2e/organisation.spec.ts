import { existsSync } from 'node:fs';
import { join } from 'node:path';
import { env, expect, expectAccessible, lookupIds, signIn, test } from './support';

test('an import can be previewed, confirmed and undone', async ({ page }) => {
  await signIn(page);
  const ids = await lookupIds(page);
  await page.goto(`/admin/organisation?library=${String(ids.libraries.Shelf)}`);
  await expect(page.getByRole('radio', { name: /Managed/ })).toBeChecked();
  await expect(page.getByTestId('organisation-preview')).toContainText(
    'publications would be placed differently',
  );
  await expectAccessible(page);

  await page.getByRole('button', { name: 'Plan import' }).click();
  const batch = page.getByTestId('import-batch').first();
  await expect(batch).toContainText('Planned');
  await expect(batch).toContainText('3 planned, 0 moved');
  await expect(batch.getByRole('table')).toContainText('incoming-50.epub');
  await expectAccessible(page);

  await batch.getByRole('button', { name: 'Confirm import' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('3 books will be moved into the library.');
  await dialog.getByRole('button', { name: 'Confirm import' }).click();
  await expect(batch).toContainText('Completed');
  await expect(batch).toContainText('3 moved');
  await expect(batch.getByRole('table')).toContainText('Moved');
  expect(existsSync(join(env.books, 'incoming', 'incoming-50.epub'))).toBe(false);

  await batch.getByRole('button', { name: 'Undo import' }).click();
  await expect(dialog).toContainText('3 books will be moved back');
  await dialog.getByRole('button', { name: 'Undo import' }).click();
  await expect(batch).toContainText('Undone');
  expect(existsSync(join(env.books, 'incoming', 'incoming-50.epub'))).toBe(true);
  await expectAccessible(page);
});

test('organisation settings apply without a restart and update the preview', async ({ page }) => {
  await signIn(page);
  const ids = await lookupIds(page);
  await page.goto(`/admin/organisation?library=${String(ids.libraries.Shelf)}`);
  const template = page.getByLabel('Folder template', { exact: true });
  await template.fill('{author}/{series}/{title}');
  await expect(page.getByTestId('organisation-preview')).toContainText('publications');
  await page.getByRole('button', { name: 'Save organisation' }).click();
  await expect(page.getByText('Organisation saved and applied')).toBeVisible();
  await page.reload();
  await expect(page.getByLabel('Folder template', { exact: true })).toHaveValue(
    '{author}/{series}/{title}',
  );
  await template.fill('{author}/{title}');
  await page.getByRole('button', { name: 'Save organisation' }).click();
  await expect(page.getByText('Organisation saved and applied')).toBeVisible();
});
