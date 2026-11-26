import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { BACKDROP_AREAS, usePreferences } from '../store/preferences';
import { Backdrop, RandomBackdrop } from './Backdrop';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
  usePreferences.setState({ backdrops: { home: true, browse: true, book: true } });
  vi.restoreAllMocks();
});

const image = (): string | null | undefined =>
  host.querySelector('[data-testid="backdrop"] img')?.getAttribute('src');

describe('RandomBackdrop', () => {
  it('shows one cover chosen at random from the list', () => {
    vi.spyOn(Math, 'random').mockReturnValue(0.6);
    void act(() => {
      root.render(<RandomBackdrop area="browse" covers={['/a.jpg', null, '/b.jpg', '/c.jpg']} />);
    });
    expect(host.querySelectorAll('[data-testid="backdrop"] img')).toHaveLength(1);
    expect(image()).toBe('/b.jpg');
  });

  it('shows nothing only in the area where moving backgrounds are turned off', () => {
    usePreferences.getState().setBackdrop('home', false);
    void act(() => {
      root.render(<RandomBackdrop area="home" covers={['/a.jpg']} />);
    });
    expect(image()).toBeUndefined();
    void act(() => {
      root.render(<RandomBackdrop area="browse" covers={['/a.jpg']} />);
    });
    expect(image()).toBe('/a.jpg');
  });

  it('turns every area off for a browser that had moving backgrounds off', async () => {
    localStorage.setItem(
      'opdsy-admin-preferences',
      JSON.stringify({ state: { parallax: false }, version: 0 }),
    );
    await usePreferences.persist.rehydrate();
    const { backdrops } = usePreferences.getState();
    expect(BACKDROP_AREAS.map((area) => backdrops[area])).toEqual([false, false, false]);
    localStorage.removeItem('opdsy-admin-preferences');
  });

  it('loads the full cover behind a thumbnail preview', () => {
    vi.spyOn(Math, 'random').mockReturnValue(0);
    void act(() => {
      root.render(
        <RandomBackdrop
          area="browse"
          covers={['/api/library/publications/7/images/thumbnail-256?v=1']}
        />,
      );
    });
    const sources = [...host.querySelectorAll('[data-testid="backdrop"] img')].map((img) =>
      img.getAttribute('src'),
    );
    expect(sources).toEqual([
      '/api/library/publications/7/images/thumbnail-256?v=1',
      '/api/library/publications/7/images/cover?v=1',
    ]);
  });
});

describe('Backdrop', () => {
  it('shows the preview until the full cover has loaded', () => {
    void act(() => {
      root.render(<Backdrop area="book" src="/full.jpg" preview="/thumb.jpg" />);
    });
    const sources = (): (string | null)[] =>
      [...host.querySelectorAll('[data-testid="backdrop"] img')].map((img) =>
        img.getAttribute('src'),
      );
    const full = host.querySelector<HTMLImageElement>('img[src="/full.jpg"]');
    expect(sources()).toEqual(['/thumb.jpg', '/full.jpg']);
    expect(full?.dataset.ready).toBe('false');

    void act(() => {
      host.querySelector('img[src="/thumb.jpg"]')?.dispatchEvent(new Event('load'));
    });
    expect(host.querySelector<HTMLElement>('[data-testid="backdrop"]')?.dataset.loaded).toBe(
      'true',
    );

    void act(() => {
      full?.dispatchEvent(new Event('load'));
    });
    expect(sources()).toEqual(['/full.jpg']);
    expect(full?.dataset.ready).toBe('true');
  });
});
