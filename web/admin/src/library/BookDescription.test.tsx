import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import { BookDescription, COLLAPSE_LENGTH } from './BookDescription';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

const toggle = (): HTMLButtonElement | null => host.querySelector('button');

describe('BookDescription', () => {
  it('shows short descriptions in full without a toggle', () => {
    void act(() => {
      root.render(<BookDescription html="<p>Short.</p>" />);
    });
    expect(host.textContent).toContain('Short.');
    expect(toggle()).toBeNull();
  });

  it('collapses long descriptions until expanded', () => {
    const long = `<p>${'word '.repeat(COLLAPSE_LENGTH / 4)}</p><p>Ending.</p>`;
    void act(() => {
      root.render(<BookDescription html={long} />);
    });
    const button = toggle();
    expect(button?.getAttribute('aria-expanded')).toBe('false');
    expect(host.textContent).toContain('Ending.');
    void act(() => {
      button?.click();
    });
    expect(toggle()?.getAttribute('aria-expanded')).toBe('true');
  });
});
