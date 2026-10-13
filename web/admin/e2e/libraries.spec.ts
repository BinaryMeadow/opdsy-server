import { env, expect, expectAccessible, lookupIds, signIn, test } from './support';

test.beforeEach(async ({ page }) => {
  await signIn(page);
});

test('a library shows both OPDS addresses with copy buttons and a QR code', async ({
  page,
  context,
}) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  const ids = await lookupIds(page);
  const id = String(ids.libraries.Fiction);
  await page.goto(`/admin/libraries/${id}`);
  const v2 = page.getByTestId('opds-v2');
  const v1 = page.getByTestId('opds-v1');
  await expect(v2).toHaveText(`${env.main}/opds/v2/libraries/${id}`);
  await expect(v1).toHaveText(`${env.main}/opds/v1.2/libraries/${id}`);

  await page.getByRole('button', { name: 'Copy the OPDS 2.0 address for Fiction' }).click();
  await expect(page.getByText('Copied to the clipboard')).toBeVisible();
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(
    `${env.main}/opds/v2/libraries/${id}`,
  );

  const qr = page.getByRole('img', { name: /QR code for/ });
  await expect(qr).toHaveAttribute('data-qr-value', `${env.main}/opds/v2/libraries/${id}`);
  await page.getByRole('button', { name: 'OPDS 1.2', exact: true }).click();
  await expect(qr).toHaveAttribute('data-qr-value', `${env.main}/opds/v1.2/libraries/${id}`);
  const markup = await qr.evaluate((element) => element.outerHTML);
  expect(markup).not.toContain(env.password);
  expect(markup).not.toContain('@');

  const decoded = await qr.evaluate(async (element) => {
    const detectorType = (window as unknown as { BarcodeDetector?: unknown }).BarcodeDetector;
    if (detectorType === undefined) {
      return null;
    }
    const copy = element.cloneNode(true) as SVGSVGElement;
    const sources = element.querySelectorAll('rect, path');
    copy.querySelectorAll('rect, path').forEach((shape, index) => {
      const source = sources.item(index);
      shape.setAttribute('fill', getComputedStyle(source).fill);
    });
    copy.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
    const serialised = new XMLSerializer().serializeToString(copy);
    const image = new Image();
    image.src = `data:image/svg+xml;base64,${btoa(serialised)}`;
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = 600;
    canvas.height = 600;
    const drawing = canvas.getContext('2d');
    if (drawing === null) {
      return null;
    }
    drawing.fillStyle = '#ffffff';
    drawing.fillRect(0, 0, 600, 600);
    drawing.drawImage(image, 0, 0, 600, 600);
    const Detector = detectorType as new (options: { formats: string[] }) => {
      detect: (source: HTMLCanvasElement) => Promise<{ rawValue: string }[]>;
    };
    const found = await new Detector({ formats: ['qr_code'] }).detect(canvas);
    return found[0]?.rawValue ?? '';
  });
  if (decoded === null) {
    test.info().annotations.push({
      type: 'note',
      description: 'BarcodeDetector is not available; the Vitest QR decoder covers decoding.',
    });
  } else {
    expect(decoded).toBe(`${env.main}/opds/v1.2/libraries/${id}`);
  }
  await expectAccessible(page);
});

test('a library can be added and deleted', async ({ page }) => {
  await page.goto('/admin/libraries');
  await page.getByRole('link', { name: 'Add library' }).click();
  await page.getByLabel('Name', { exact: true }).fill('Temporary');
  await page.getByLabel('Folder', { exact: true }).fill('temporary');
  await page.getByRole('button', { name: 'Create library' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Temporary' })).toBeVisible();
  await expect(page.getByTestId('opds-v2')).toContainText('/opds/v2/libraries/');
  await page.getByRole('button', { name: 'Delete library' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toContainText('Delete Temporary?');
  await dialog.getByRole('button', { name: 'Delete library' }).click();
  await expect(page).toHaveURL(/\/admin\/libraries$/);
  await expect(page.getByTestId('library-card').filter({ hasText: 'Temporary' })).toHaveCount(0);
});
