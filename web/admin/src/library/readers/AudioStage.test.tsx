import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import { AudioStage } from './AudioStage';

vi.mock('./Spectrum', () => ({ Spectrum: () => null }));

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

function render(index: number, segmentCount: number, onStep = vi.fn()): void {
  void act(() => {
    root.render(
      <AudioStage
        audioRef={{ current: null }}
        cover={null}
        title="The Time Machine"
        author="H. G. Wells"
        heading={`Chapter ${String(index + 1)}`}
        playing={false}
        segment={{ index, title: `Chapter ${String(index + 1)}`, start: 0, end: 100 }}
        segmentCount={segmentCount}
        absolute={0}
        duration={100}
        speed={1}
        onSpeed={() => undefined}
        onSeekTo={() => undefined}
        onSeek={() => undefined}
        onStep={onStep}
        onToggle={() => undefined}
      />,
    );
  });
}

function button(label: string): HTMLButtonElement | null {
  return host.querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`);
}

describe('AudioStage', () => {
  it('shows the segment as a heading with its position and the byline', () => {
    render(2, 12);
    expect(host.querySelector('h2')?.textContent).toBe('Chapter 3');
    expect(host.textContent).toContain('Chapter 3 of 12');
    expect(host.textContent).toContain('by H. G. Wells');
  });

  it('steps between chapters from the transport', () => {
    const onStep = vi.fn();
    render(2, 12, onStep);
    void act(() => {
      button('Previous chapter')?.click();
      button('Next chapter')?.click();
    });
    expect(onStep.mock.calls).toEqual([[-1], [1]]);
  });

  it('disables previous on the first chapter and next on the last', () => {
    render(0, 3);
    expect(button('Previous chapter')?.disabled).toBe(true);
    expect(button('Next chapter')?.disabled).toBe(false);
    render(2, 3);
    expect(button('Previous chapter')?.disabled).toBe(false);
    expect(button('Next chapter')?.disabled).toBe(true);
  });

  it('omits the position and chapter buttons for a single segment', () => {
    render(0, 1);
    expect(host.textContent).not.toContain('Chapter 1 of');
    expect(button('Previous chapter')).toBeNull();
    expect(button('Next chapter')).toBeNull();
  });
});
