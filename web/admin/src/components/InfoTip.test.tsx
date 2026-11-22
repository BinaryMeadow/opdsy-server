import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import { InfoTip } from './InfoTip';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function render(): { button: HTMLButtonElement; note: HTMLElement } {
  void act(() => {
    root.render(<InfoTip label="Folder">Explained</InfoTip>);
  });
  const button = host.querySelector('button');
  const note = host.querySelector<HTMLElement>('[role="note"]');
  if (button === null || note === null) {
    throw new Error('InfoTip did not render');
  }
  return { button, note };
}

describe('InfoTip', () => {
  it('shows the explanation only when asked', () => {
    const { button, note } = render();
    expect(note.hidden).toBe(true);
    void act(() => {
      button.click();
    });
    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(note.hidden).toBe(false);
    expect(note.textContent).toBe('Explained');
  });

  it('closes on Escape and returns focus to the button', () => {
    const { button, note } = render();
    void act(() => {
      button.click();
    });
    void act(() => {
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    });
    expect(note.hidden).toBe(true);
    expect(document.activeElement).toBe(button);
  });

  it('closes when you click elsewhere', () => {
    const { button, note } = render();
    void act(() => {
      button.click();
    });
    void act(() => {
      document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    });
    expect(note.hidden).toBe(true);
  });
});
