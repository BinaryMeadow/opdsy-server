import type { Page } from '@playwright/test';
import { DISABLED_RELEASE_PATH } from './environment';
import {
  env,
  expect,
  expectAccessible,
  feedRequests,
  screenshot,
  test,
  applyPreferences,
} from './support';

test.use({ baseURL: env.wizard });

const PASSWORD = 'wizard password for e2e';

const ADVANCES = { account: 0, library: 0, organisation: 1, scan: 2 } as const;

type Step = keyof typeof ADVANCES;

const VARIANTS = [
  { theme: 'light', dir: 'ltr', locale: 'en-GB' },
  { theme: 'dark', dir: 'rtl', locale: 'ar' },
  { theme: 'light', dir: 'rtl', locale: 'ar' },
] as const;

async function captureWidths(page: Page, name: string): Promise<void> {
  for (const width of [320, 1280]) {
    await page.setViewportSize({ width, height: 800 });
    await expectAccessible(page);
    await screenshot(page, `${name}-${String(width)}`);
  }
}

async function captureVariant(
  page: Page,
  step: Step,
  variant: (typeof VARIANTS)[number],
): Promise<void> {
  const other = await page.context().newPage();
  await applyPreferences(other, { theme: variant.theme, locale: variant.locale });
  await other.goto('/admin/setup');
  const steps = other.locator('ol li');
  const first = step === 'account' ? 0 : 1;
  const advance = ADVANCES[step];
  for (let position = 0; position < advance; position += 1) {
    await expect(steps.nth(first + position)).toHaveAttribute('aria-current', 'step');
    await other.locator('form button[type="submit"]').click();
  }
  await expect(steps.nth(first + advance)).toHaveAttribute('aria-current', 'step');
  await expect(other.getByRole('heading', { level: 2 })).toBeVisible();
  await captureWidths(other, `setup-${step}-${variant.theme}-${variant.dir}`);
  await other.close();
}

async function capture(page: Page, step: Step): Promise<void> {
  await expect(page.getByRole('heading', { level: 2 })).toBeVisible();
  await captureWidths(page, `setup-${step}-dark-ltr`);
  for (const variant of VARIANTS) {
    await captureVariant(page, step, variant);
  }
}

test('first run walks through the wizard and ends on a dashboard with a scanning library', async ({
  page,
}) => {
  await applyPreferences(page, {});
  await page.goto('/admin/');
  await expect(page).toHaveURL(/\/admin\/setup$/u);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Set up OPDSy Server');
  await capture(page, 'account');

  await page.getByLabel('User name').fill('wizard-admin');
  await page.getByLabel('New password').fill(PASSWORD);
  await page.getByLabel('Confirm password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Create administrator' }).click();

  await expect(
    page.getByRole('heading', { level: 2, name: 'Add your first library' }),
  ).toBeVisible();
  await capture(page, 'library');
  await page.getByLabel('Name', { exact: true }).fill('Bookshelf');
  await page.getByRole('button', { name: 'Continue' }).click();

  await expect(
    page.getByRole('heading', { level: 2, name: 'Choose how files are organised' }),
  ).toBeVisible();
  await capture(page, 'organisation');
  await page.getByRole('radio', { name: /Leave files alone/u }).check();
  await page.getByRole('button', { name: 'Continue' }).click();

  await expect(page.getByRole('heading', { level: 2, name: 'Scan your library' })).toBeVisible();
  await capture(page, 'scan');
  await page.getByRole('button', { name: 'Start scanning' }).click();

  await expect(page).toHaveURL(/\/admin\/?$/u);
  const card = page.getByTestId('library-card').filter({ hasText: 'Bookshelf' });
  await expect(card.getByTestId('library-scanning').or(card.getByText('Queued'))).toBeVisible();
  await expectAccessible(page);
  await screenshot(page, 'setup-done-dark-ltr-1280');
  await expect(page.getByTestId('update-notice')).toHaveCount(0);
  expect((await feedRequests())[DISABLED_RELEASE_PATH] ?? 0).toBe(0);
});
