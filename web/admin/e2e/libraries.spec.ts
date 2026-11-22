import { env, expect, expectAccessible, signIn, test } from './support';

test.beforeEach(async ({ page }) => {
  await signIn(page);
});

test('settings shows one catalogue address for every library with copy buttons', async ({
  page,
  context,
}) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.goto('/admin/settings');
  const v2 = page.getByTestId('opds-v2');
  const v1 = page.getByTestId('opds-v1');
  await expect(v2).toHaveText(`${env.main}/opds/v2`);
  await expect(v1).toHaveText(`${env.main}/opds/v1.2`);

  await page.getByRole('button', { name: 'Copy the OPDS 2.0 address' }).click();
  await expect(page.getByText('Copied to the clipboard')).toBeVisible();
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(`${env.main}/opds/v2`);

  await expectAccessible(page);
});

test('a library can be added and deleted', async ({ page }) => {
  await page.goto('/admin/libraries');
  await page.getByRole('link', { name: 'Add library' }).click();
  await page.getByLabel('Name', { exact: true }).fill('Temporary');
  await page.getByLabel('Folder', { exact: true }).fill('temporary');
  await page.getByRole('button', { name: 'Create library' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Temporary' })).toBeVisible();
  await page.getByRole('button', { name: 'Delete library' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('Delete Temporary?');
  await dialog.getByRole('button', { name: 'Delete library' }).click();
  await expect(page).toHaveURL(/\/admin\/libraries$/);
  await expect(page.getByTestId('library-card').filter({ hasText: 'Temporary' })).toHaveCount(0);
});
