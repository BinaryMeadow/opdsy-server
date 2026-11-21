import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { ICON_NAMES, Icon } from './Icon';

describe('Icon', () => {
  it.each(ICON_NAMES)('%s renders a decorative svg with drawn content', (name) => {
    const host = document.createElement('div');
    host.innerHTML = renderToStaticMarkup(<Icon name={name} size={24} />);
    const svg = host.querySelector('svg');
    expect(svg?.getAttribute('aria-hidden')).toBe('true');
    expect(svg?.getAttribute('viewBox')).toBe('0 0 24 24');
    expect(svg?.getAttribute('width')).toBe('24');
    expect(svg?.children.length).toBeGreaterThan(0);
  });
});
