import { describe, expect, it } from 'vitest';
import tokens from '../styles/tokens.css?raw';
import { ACCENT_PRESETS } from './accents';
import { contrastRatio, onAccent } from './contrast';

const DARK_BACKGROUND = '#0B0B0F';
const DARK_SURFACE = '#15151D';

function declaration(selector: string, property: string): string | undefined {
  const start = tokens.indexOf(selector);
  if (start < 0) {
    return undefined;
  }
  const block = tokens.slice(start, tokens.indexOf('}', start));
  const match = new RegExp(`${property}:\\s*(#[0-9A-Fa-f]{6})`).exec(block);
  return match?.[1];
}

describe('accent presets', () => {
  it.each(ACCENT_PRESETS)('$id meets 4.5:1 against its foreground', (preset) => {
    expect(contrastRatio(preset.colour, preset.foreground)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(ACCENT_PRESETS)('$id foreground is the higher contrast of black or white', (preset) => {
    const other = preset.foreground === '#000000' ? '#FFFFFF' : '#000000';
    expect(contrastRatio(preset.colour, preset.foreground)).toBeGreaterThanOrEqual(
      contrastRatio(preset.colour, other),
    );
  });

  it.each(ACCENT_PRESETS)('$id is visible as a focus ring on the dark theme', (preset) => {
    expect(contrastRatio(preset.colour, DARK_BACKGROUND)).toBeGreaterThanOrEqual(3);
    expect(contrastRatio(preset.colour, DARK_SURFACE)).toBeGreaterThanOrEqual(3);
  });

  it.each(ACCENT_PRESETS)('$id matches the token file', (preset) => {
    const selector = `[data-accent='${preset.id}']`;
    expect(declaration(selector, '--color-accent')?.toUpperCase()).toBe(preset.colour);
    expect(declaration(selector, '--color-on-accent')?.toUpperCase()).toBe(preset.foreground);
  });

  it('picks white on a dark accent', () => {
    expect(onAccent('#202020')).toBe('#FFFFFF');
  });
});

describe('theme text', () => {
  it.each([
    ['dark', '#F5F5FA', DARK_BACKGROUND],
    ['dark muted', '#9A9AB0', DARK_SURFACE],
    ['dark danger', '#FF5C7C', DARK_SURFACE],
    ['dark success', '#46D39A', DARK_SURFACE],
    ['dark warning', '#FFB454', DARK_SURFACE],
    ['light', '#000000', '#FFFFFF'],
    ['light muted', '#3A3A3A', '#F2F2F2'],
    ['light faint', '#5A5A5A', '#FFFFFF'],
    ['light danger', '#8A0016', '#F7E4E7'],
    ['light success', '#0A5A2E', '#FFFFFF'],
    ['light warning', '#6A4A00', '#FFFFFF'],
  ])('%s text meets 4.5:1', (_name, foreground, background) => {
    expect(contrastRatio(foreground, background)).toBeGreaterThanOrEqual(4.5);
  });
});
