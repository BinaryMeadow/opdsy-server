import { expect, lookupIds, signIn, test } from './support';

test('organisation settings apply without a restart and update the preview', async ({ page }) => {
  await signIn(page);
  const ids = await lookupIds(page);
  await page.goto(`/admin/libraries/${String(ids.libraries.Shelf)}`);
  const template = page.getByLabel('Folder template', { exact: true });
  await template.fill('{author}/{series}/{title}');
  await expect(page.getByTestId('organisation-preview')).toContainText('publications');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByText('Changes saved')).toBeVisible();
  await page.reload();
  await expect(page.getByLabel('Folder template', { exact: true })).toHaveValue(
    '{author}/{series}/{title}',
  );
  await template.fill('{author}/{title}');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByText('Changes saved')).toBeVisible();
});
