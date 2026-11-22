import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { usePreferences } from '../store/preferences';
import { RandomBackdrop } from './Backdrop';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
  usePreferences.setState({ parallax: true });
  vi.restoreAllMocks();
});

const image = (): string | null | undefined =>
  host.querySelector('[data-testid="backdrop"] img')?.getAttribute('src');

describe('RandomBackdrop', () => {
  it('shows one cover chosen at random from the list', () => {
    vi.spyOn(Math, 'random').mockReturnValue(0.6);
    void act(() => {
      root.render(<RandomBackdrop covers={['/a.jpg', null, '/b.jpg', '/c.jpg']} />);
    });
    expect(host.querySelectorAll('[data-testid="backdrop"] img')).toHaveLength(1);
    expect(image()).toBe('/b.jpg');
  });

  it('shows nothing when moving backgrounds are turned off', () => {
    usePreferences.setState({ parallax: false });
    void act(() => {
      root.render(<RandomBackdrop covers={['/a.jpg']} />);
    });
    expect(image()).toBeUndefined();
  });
});
