import { join } from 'node:path';
import type { Page } from '@playwright/test';
import { ADMIN_USER } from './environment';
import {
  env,
  expect,
  expectAccessible,
  screenshot,
  SCREENSHOTS,
  signIn,
  test,
  applyPreferences,
  WIDTHS,
} from './support';

const DIRECTIONS = [
  ['ltr', 'en-GB'],
  ['rtl', 'ar'],
] as const;

async function tabTo(page: Page, name: string, limit = 40): Promise<void> {
  for (let index = 0; index < limit; index += 1) {
    await page.keyboard.press('Tab');
    const focused = await page.evaluate(() => {
      const element = document.activeElement;
      return element?.getAttribute('aria-label') ?? element?.textContent.trim() ?? '';
    });
    if (focused === name) {
      return;
    }
  }
  throw new Error(`Could not reach ${name} with the keyboard`);
}

for (const [direction, locale] of DIRECTIONS) {
  for (const width of WIDTHS) {
    test(`the OPDSy icon stays top left while scrolled (${direction}, ${String(width)} px)`, async ({
      page,
    }) => {
      await applyPreferences(page, { locale });
      await page.setViewportSize({ width, height: 640 });
      await signIn(page);
      await page.goto('/admin/publications');
      await expect(page.getByTestId('publications')).toBeVisible();
      await expect(page.locator('html')).toHaveAttribute('dir', direction);
      await page.mouse.wheel(0, 1500);
      await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(200);
      const box = await page.getByTestId('opdsy-home').boundingBox();
      expect(box).not.toBeNull();
      expect(box!.x).toBeLessThanOrEqual(24);
      expect(box!.y).toBeLessThanOrEqual(24);
      expect(box!.width).toBeGreaterThanOrEqual(44);
      expect(box!.height).toBeGreaterThanOrEqual(44);
      await page.screenshot({
        path: join(SCREENSHOTS, `shell-icon-${direction}-${String(width)}.png`),
      });
    });
  }
}

test('the skip link appears on focus and moves focus to the main content', async ({ page }) => {
  await signIn(page);
  await page.goto('/admin/');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await page.keyboard.press('Tab');
  const skip = page.getByRole('link', { name: 'Skip to main content' });
  await expect(skip).toBeFocused();
  await expect(skip).toBeInViewport();
  await page.keyboard.press('Enter');
  await expect(page.locator('#main')).toBeFocused();
});

test('sign in works with the keyboard alone and explains a refused password', async ({ page }) => {
  await page.goto('/admin/sign-in');
  await expect(page.getByRole('heading', { level: 1, name: 'Sign in' })).toBeVisible();
  await expectAccessible(page);
  await page.getByLabel('User name').focus();
  await page.keyboard.type(ADMIN_USER);
  await page.keyboard.press('Tab');
  await page.keyboard.type('not the password');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('alert')).toContainText('The user name or password is incorrect');
  await expectAccessible(page);
  await screenshot(page, 'sign-in-refused');

  await page.getByLabel('Password', { exact: true }).fill('');
  await page.getByLabel('Password', { exact: true }).focus();
  await page.keyboard.type(env.password);
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/admin\/?$/u);
  await expect(page.getByTestId('dashboard-libraries')).toBeVisible();

  await tabTo(page, 'Libraries');
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/admin\/libraries$/u);
});

test('the menu opens and closes with the keyboard on a small screen', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await signIn(page);
  await page.goto('/admin/');
  const menu = page.getByRole('button', { name: 'Menu', exact: true });
  await expect(menu).toHaveAttribute('aria-expanded', 'false');
  await menu.focus();
  await page.keyboard.press('Enter');
  await expect(menu).toHaveAttribute('aria-expanded', 'true');
  const nav = page.getByRole('navigation', { name: 'Main' });
  await expect(nav.getByRole('link', { name: 'Users' })).toBeVisible();
  await expectAccessible(page);
  await screenshot(page, 'menu-open-320');
  await page.keyboard.press('Escape');
  await expect(menu).toHaveAttribute('aria-expanded', 'false');
  await expect(menu).toBeFocused();
  await expect(nav.getByRole('link', { name: 'Users' })).toBeHidden();
});
