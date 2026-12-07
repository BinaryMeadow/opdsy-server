import { RELEASE_PATH } from './environment';
import { apiSend, expect, expectAccessible, feedRequests, signIn, test } from './support';

test('the update notice and version page can be turned off and then makes no outbound calls', async ({
  page,
}) => {
  await signIn(page);
  await page.goto('/admin/');
  const notice = page.getByTestId('update-notice');
  await expect(notice).toHaveText('9.9.0 is available');
  await expect(notice).not.toContainText('docker pull');
  await expectAccessible(page);

  await page.goto('/admin/version');
  const upgrade = page.getByTestId('version-upgrade');
  await expect(upgrade).toContainText('docker pull ghcr.io/binarymeadow/opdsy-server:9.9.0');
  await expectAccessible(page);
  const settings = page.getByTestId('update-settings');
  const toggle = settings.getByLabel('Check for new versions', { exact: true });
  await expect(toggle).toBeChecked();
  await toggle.uncheck();
  await expect(toggle).not.toBeChecked();
  await expect(page.getByTestId('version-upgrade')).toHaveCount(0);
  await expect(settings.getByRole('button', { name: 'Check now' })).toBeDisabled();

  const before = (await feedRequests())[RELEASE_PATH] ?? 0;
  await page.reload();
  await page.goto('/admin/');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await expect(page.getByTestId('update-notice')).toHaveCount(0);
  const checked = await apiSend(page, 'POST', '/api/admin/update/check');
  expect(((await checked.json()) as { enabled: boolean }).enabled).toBe(false);
  expect((await feedRequests())[RELEASE_PATH] ?? 0).toBe(before);

  await page.goto('/admin/version');
  await page
    .getByTestId('update-settings')
    .getByLabel('Check for new versions', { exact: true })
    .check();
  await expect(page.getByTestId('version-upgrade')).toBeVisible();
  await page.goto('/admin/');
  await expect(page.getByTestId('update-notice')).toBeVisible();
});
