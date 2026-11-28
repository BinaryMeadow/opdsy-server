import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { DeleteBook } from './DeleteBook';

const state = vi.hoisted(() => ({
  canDelete: true,
  mutate: vi.fn((_id: number, options: { onSuccess: () => void }) => {
    options.onSuccess();
  }),
}));

vi.mock('../api/publications', () => ({
  usePublication: () => ({ data: { canDelete: state.canDelete } }),
  useDeletePublication: () => ({
    mutate: state.mutate,
    isPending: false,
    isError: false,
    error: null,
  }),
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function showModal(this: HTMLDialogElement) {
    this.open = true;
  };
  HTMLDialogElement.prototype.close = function close(this: HTMLDialogElement) {
    this.open = false;
  };
  return initialiseI18n('en-GB');
});

afterEach(() => {
  state.mutate.mockClear();
  void act(() => {
    root.render(null);
  });
});

function render(): void {
  void act(() => {
    root.render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter initialEntries={['/books/7']}>
          <Routes>
            <Route path="/" element={<p>Home page</p>} />
            <Route path="/books/7" element={<DeleteBook publicationId={7} title="Dune" />} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    );
  });
}

function buttons(label: string): HTMLButtonElement[] {
  return [...document.querySelectorAll<HTMLButtonElement>('button')].filter(
    (button) => button.textContent === label,
  );
}

describe('DeleteBook', () => {
  it('is disabled when the book is in a read-only library', () => {
    state.canDelete = false;
    render();
    const [button] = buttons('Delete book');
    expect(button?.disabled).toBe(true);
    expect(button?.title).toContain('cannot be deleted');
  });

  it('deletes after confirmation and returns to the library home', () => {
    state.canDelete = true;
    render();
    void act(() => {
      buttons('Delete book')[0]?.click();
    });
    expect(state.mutate).not.toHaveBeenCalled();
    expect(document.body.textContent).toContain('Delete Dune?');
    void act(() => {
      buttons('Delete book').at(-1)?.click();
    });
    expect(state.mutate).toHaveBeenCalledWith(7, expect.anything());
    expect(host.textContent).toBe('Home page');
  });
});
