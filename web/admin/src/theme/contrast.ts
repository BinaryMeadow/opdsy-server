function channel(value: number): number {
  const scaled = value / 255;
  return scaled <= 0.03928 ? scaled / 12.92 : Math.pow((scaled + 0.055) / 1.055, 2.4);
}

function relativeLuminance(hex: string): number {
  const raw = hex.trim().replace(/^#/, '');
  const full = raw.length === 3 ? raw.replace(/./g, (c) => c + c) : raw;
  if (!/^[0-9a-fA-F]{6}$/.test(full)) {
    return 0;
  }
  const red = channel(parseInt(full.slice(0, 2), 16));
  const green = channel(parseInt(full.slice(2, 4), 16));
  const blue = channel(parseInt(full.slice(4, 6), 16));
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

export function contrastRatio(first: string, second: string): number {
  const a = relativeLuminance(first);
  const b = relativeLuminance(second);
  const high = Math.max(a, b);
  const low = Math.min(a, b);
  return (high + 0.05) / (low + 0.05);
}

export function onAccent(accent: string): string {
  return contrastRatio('#000000', accent) >= contrastRatio('#FFFFFF', accent)
    ? '#000000'
    : '#FFFFFF';
}
