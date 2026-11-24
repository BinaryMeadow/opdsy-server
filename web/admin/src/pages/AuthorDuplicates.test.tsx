import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import type { AuthorDuplicateGroup } from '../api/duplicates';
import { initialiseI18n } from '../i18n';
import { AuthorGroup } from './AuthorDuplicates';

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

const group: AuthorDuplicateGroup = {
  key: 'ian mortimer',
  suggested: 'Ian Mortimer',
  totalPublications: 3,
  variants: [
    { id: 1, name: 'Ian Mortimer', publications: 2 },
    { id: 2, name: 'Mortimer, Ian', publications: 1 },
  ],
};

function render(onMerge: (value: AuthorDuplicateGroup, name: string) => void): void {
  void act(() => {
    root.render(
      <MemoryRouter>
        <AuthorGroup group={group} busy={false} onMerge={onMerge} />
      </MemoryRouter>,
    );
  });
}

describe('AuthorGroup', () => {
  it('preselects the most used name and merges into the chosen one', () => {
    const onMerge = vi.fn();
    render(onMerge);
    const radios = [...host.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    expect(radios.map((radio) => [radio.value, radio.checked])).toEqual([
      ['Ian Mortimer', true],
      ['Mortimer, Ian', false],
    ]);
    expect(host.textContent).toContain('2 books');
    expect(host.textContent).toContain('Most used');

    void act(() => {
      radios[1]?.click();
    });
    const button = host.querySelector<HTMLButtonElement>('button');
    expect(button?.textContent).toBe('Use "Mortimer, Ian"');
    void act(() => {
      button?.click();
    });
    expect(onMerge).toHaveBeenCalledWith(group, 'Mortimer, Ian');
  });
});
