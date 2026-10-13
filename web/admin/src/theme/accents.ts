import { onAccent } from './contrast';

export interface AccentPreset {
  id: string;
  colour: string;
  foreground: string;
}

const PRESET_COLOURS: readonly (readonly [string, string])[] = [
  ['violet', '#7C5CFF'],
  ['sky', '#5CC9FF'],
  ['mint', '#46D39A'],
  ['sun', '#FFD15C'],
  ['tangerine', '#FF8A5C'],
  ['rose', '#FF5C7C'],
  ['orchid', '#B45CFF'],
  ['seafoam', '#5CFFB0'],
];

export const ACCENT_PRESETS: readonly AccentPreset[] = PRESET_COLOURS.map(([id, colour]) => ({
  id,
  colour,
  foreground: onAccent(colour),
}));

export const DEFAULT_ACCENT = 'violet';

export function isAccentId(value: unknown): value is string {
  return typeof value === 'string' && ACCENT_PRESETS.some((preset) => preset.id === value);
}
