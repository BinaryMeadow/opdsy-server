import { describe, expect, it } from 'vitest';
import tokens from '../styles/tokens.css?raw';
import { ACCENT_PRESETS } from './accents';
import { contrastRatio, onAccent } from './contrast';

const DARK_BACKGROUND = '#0B0B0F';
const DARK_SURFACE = '#15151D';
const DARK_SURFACE_ALT = '#1E1E2A';
const SEPIA_BACKGROUND = '#F4ECD8';
const LIGHT_BACKGROUND = '#F6F6FA';
const LIGHT_SURFACE_ALT = '#EEEEF4';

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

  it.each(ACCENT_PRESETS)('$id has a chip that carries a white glyph', (preset) => {
    const chip = declaration(`[data-accent='${preset.id}']`, '--color-accent-chip');
    expect(chip).toBeDefined();
    expect(contrastRatio(chip ?? '', '#FFFFFF')).toBeGreaterThanOrEqual(3);
  });

  it.each(ACCENT_PRESETS)('$id has a light theme variant readable on light surfaces', (preset) => {
    const selector = `[data-theme='light'][data-accent='${preset.id}']`;
    const colour = declaration(selector, '--color-accent');
    const foreground = declaration(selector, '--color-on-accent');
    const soft = declaration(selector, '--color-accent-soft');
    expect(colour && foreground && soft).toBeTruthy();
    expect(contrastRatio(colour!, foreground!)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(colour!, '#FFFFFF')).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(colour!, LIGHT_BACKGROUND)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(colour!, LIGHT_SURFACE_ALT)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio('#14141C', soft!)).toBeGreaterThanOrEqual(4.5);
  });

  it.each(ACCENT_PRESETS)('$id has a reader paper accent readable on light and sepia', (preset) => {
    const colour = declaration(`[data-accent='${preset.id}']`, '--reader-paper-accent');
    expect(colour).toBeDefined();
    for (const background of ['#FFFFFF', SEPIA_BACKGROUND]) {
      expect(contrastRatio(colour ?? '', background)).toBeGreaterThanOrEqual(4.5);
    }
  });

  it.each(ACCENT_PRESETS)('$id text colour is readable on dark surfaces', (preset) => {
    const declared = declaration(`[data-accent='${preset.id}']`, '--color-accent-text');
    const colour = declared ?? preset.colour;
    expect(contrastRatio(colour, DARK_SURFACE)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(colour, DARK_SURFACE_ALT)).toBeGreaterThanOrEqual(4.5);
  });

  it('picks white on a dark accent', () => {
    expect(onAccent('#202020')).toBe('#FFFFFF');
  });
});

describe('theme text', () => {
  it.each([
    ['dark', '#F5F5FA', DARK_BACKGROUND],
    ['dark muted', '#9A9AB0', DARK_SURFACE],
    ['dark faint', '#8A8AA3', DARK_SURFACE_ALT],
    ['reader paper danger', '#B3133A', SEPIA_BACKGROUND],
    ['dark danger', '#FF5C7C', DARK_SURFACE],
    ['dark success', '#46D39A', DARK_SURFACE],
    ['dark warning', '#FFB454', DARK_SURFACE],
    ['light', '#14141C', LIGHT_BACKGROUND],
    ['light muted', '#5A5A70', LIGHT_SURFACE_ALT],
    ['light faint', '#6B6B80', '#FFFFFF'],
    ['light danger', '#C2183A', '#FCE8EC'],
    ['light success', '#0F7A4E', '#FFFFFF'],
    ['light warning', '#8A5A00', '#FFFFFF'],
  ])('%s text meets 4.5:1', (_name, foreground, background) => {
    expect(contrastRatio(foreground, background)).toBeGreaterThanOrEqual(4.5);
  });
});
