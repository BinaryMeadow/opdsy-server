import type { ReactNode } from 'react';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import type { WebAudiobook } from '../types';
import { useAudioDrawer } from './AudioContents';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

const book: WebAudiobook = {
  duration: 300,
  tracks: [{ index: 0, fileId: 1, mediaType: 'audio/mpeg', title: null, duration: 300, start: 0 }],
  chapters: [
    { title: 'Opening', start: 0 },
    { title: 'Middle', start: 100 },
    { title: 'Ending', start: 200 },
  ],
};

function Harness({
  audiobook,
  onChoose,
}: {
  audiobook: WebAudiobook;
  onChoose: (track: number, time: number, play: boolean) => void;
}): ReactNode {
  const drawer = useAudioDrawer({
    book: audiobook,
    current: 0,
    absolute: 120,
    playing: false,
    onChoose,
  });
  return (
    <>
      {drawer.toggle}
      {drawer.panel}
    </>
  );
}

const button = (name: string): HTMLButtonElement | undefined =>
  [...host.querySelectorAll('button')].find((item) => item.getAttribute('aria-label') === name);

describe('useAudioDrawer', () => {
  it('keeps chapters out of view until the drawer is opened', () => {
    const onChoose = vi.fn();
    void act(() => {
      root.render(<Harness audiobook={book} onChoose={onChoose} />);
    });
    expect(host.querySelector('nav')).toBeNull();

    void act(() => {
      button('Chapters')?.click();
    });
    const nav = host.querySelector('nav');
    expect(nav?.getAttribute('aria-label')).toBe('Chapters');
    expect(nav?.querySelector('[aria-current="true"]')?.textContent).toContain('Middle');

    void act(() => {
      [...host.querySelectorAll<HTMLButtonElement>('li button')][2]?.click();
    });
    expect(onChoose).toHaveBeenCalledWith(0, 200, true);
    expect(host.querySelector('nav')).toBeNull();
  });

  it('offers no drawer for a single track without chapters', () => {
    void act(() => {
      root.render(<Harness audiobook={{ ...book, chapters: [] }} onChoose={vi.fn()} />);
    });
    expect(host.querySelector('button')).toBeNull();
  });
});
