import type { Ids } from './support';
import {
  expectAccessible,
  lookupIds,
  screenshot,
  settle,
  signIn,
  test,
  applyPreferences,
  WIDTHS,
} from './support';

function screens(ids: Ids): [string, string][] {
  return [
    ['dashboard', '/admin/'],
    ['libraries', '/admin/libraries'],
    ['library', `/admin/libraries/${String(ids.libraries.Fiction)}`],
    ['library-new', '/admin/libraries/new'],
    ['organisation', `/admin/organisation?library=${String(ids.libraries.Shelf)}`],
    ['publications', '/admin/publications'],
    ['publication', `/admin/publications/${String(ids.publication)}`],
    ['scans', '/admin/scans'],
    ['users', '/admin/users'],
    ['user', `/admin/users/${String(ids.adminUser)}`],
    ['health', '/admin/health'],
    ['logs', '/admin/logs'],
    ['data', '/admin/data'],
    ['settings', '/admin/settings'],
    ['not-found', '/admin/no-such-page'],
  ];
}

const THEMES = ['dark', 'light'] as const;
const DIRECTIONS = [
  ['ltr', 'en-GB'],
  ['rtl', 'ar'],
] as const;

for (const theme of THEMES) {
  for (const [direction, locale] of DIRECTIONS) {
    for (const width of WIDTHS) {
      test(`every screen is accessible: ${theme} ${direction} ${String(width)} px`, async ({
        page,
      }) => {
        test.setTimeout(180_000);
        const capture = width !== 768;
        await applyPreferences(page, { theme, locale });
        await page.setViewportSize({ width, height: 900 });
        await page.goto('/admin/sign-in');
        await settle(page);
        await expectAccessible(page);
        if (capture) {
          await screenshot(page, `sign-in-${theme}-${direction}-${String(width)}`);
        }
        await signIn(page);
        const ids = await lookupIds(page);
        for (const [name, path] of screens(ids)) {
          await test.step(name, async () => {
            await page.goto(path);
            await settle(page);
            await expectAccessible(page);
            if (capture) {
              await screenshot(page, `${name}-${theme}-${direction}-${String(width)}`);
            }
          });
        }
      });
    }
  }
}
