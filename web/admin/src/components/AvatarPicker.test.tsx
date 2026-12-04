import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AvatarPicker } from './AvatarPicker';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function render(value: string, onChange: (value: string) => void): HTMLInputElement[] {
  void act(() => {
    root.render(<AvatarPicker value={value} name="robin" onChange={onChange} />);
  });
  return [...host.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
}

describe('AvatarPicker', () => {
  it('offers an initial and every preset, with the current one checked', () => {
    const radios = render('fox', vi.fn());
    expect(radios.map((radio) => radio.value)).toEqual([
      '',
      'cat',
      'fox',
      'owl',
      'bear',
      'panda',
      'rabbit',
      'frog',
      'penguin',
      'lion',
      'koala',
      'mouse',
      'whale',
    ]);
    expect(radios.find((radio) => radio.checked)?.value).toBe('fox');
    expect(host.querySelector('[data-avatar=""]')?.getAttribute('data-initial')).toBe('R');
  });

  it('reports the chosen preset', () => {
    const onChange = vi.fn();
    const radios = render('', onChange);
    void act(() => {
      radios.find((radio) => radio.value === 'owl')?.click();
    });
    expect(onChange).toHaveBeenCalledWith('owl');
  });
});
