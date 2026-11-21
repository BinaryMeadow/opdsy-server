import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import { Paged } from './Pager';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

function List({ items }: { items: readonly number[] }) {
  return (
    <Paged items={items} take={2}>
      {(visible) => <p data-testid="rows">{visible.join(',')}</p>}
    </Paged>
  );
}

const host = document.createElement('div');
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function rows(): string | null | undefined {
  return host.querySelector('[data-testid="rows"]')?.textContent;
}

function next(): void {
  const button = [...host.querySelectorAll('button')].find((item) =>
    item.textContent.includes('pager.next'),
  );
  void act(() => {
    button?.click();
  });
}

describe('Paged', () => {
  it('shows every item without a pager when they fit on one page', () => {
    void act(() => {
      root.render(<List items={[1, 2]} />);
    });
    expect(rows()).toBe('1,2');
    expect(host.querySelector('nav')).toBeNull();
  });

  it('moves between pages', () => {
    void act(() => {
      root.render(<List items={[1, 2, 3, 4, 5]} />);
    });
    expect(rows()).toBe('1,2');
    next();
    next();
    expect(rows()).toBe('5');
  });

  it('clamps to the last page when the list shrinks', () => {
    void act(() => {
      root.render(<List items={[1, 2, 3, 4, 5]} />);
    });
    next();
    next();
    void act(() => {
      root.render(<List items={[1, 2, 3]} />);
    });
    expect(rows()).toBe('3');
  });
});
