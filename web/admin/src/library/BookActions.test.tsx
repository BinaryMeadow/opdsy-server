import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { BookActions } from './BookActions';
import type { WebPublicationDetail } from './types';

const state = vi.hoisted(() => ({
  favourite: vi.fn(),
  mark: vi.fn(),
}));

vi.mock('./api', () => ({
  useFavourite: () => ({
    mutate: state.favourite,
    isPending: false,
    isError: false,
    error: null,
  }),
  useMarkProgress: () => ({ mutate: state.mark, isPending: false, isError: false, error: null }),
}));

vi.mock('../api/publications', () => ({
  usePublication: () => ({ data: { canDelete: true } }),
  useDeletePublication: () => ({ mutate: vi.fn(), isPending: false, isError: false, error: null }),
}));

vi.mock('../api/metadata', () => ({
  candidateCover: () => null,
  matchChanges: () => ({ fields: ['title'], includeCover: false }),
  useApplyMatch: () => ({
    mutate: (_changes: unknown, options: { onSuccess: () => void }) => {
      options.onSuccess();
    },
    reset: vi.fn(),
    isPending: false,
    isError: false,
    error: null,
  }),
  useMatchSearch: () => ({
    mutate: vi.fn(),
    data: {
      publicationId: 7,
      candidates: [
        {
          provider: 'test',
          providerName: 'Test',
          candidateId: '1',
          score: 0.9,
          sourceUrl: null,
          values: { title: 'Dune', authors: [], published: null, series: null },
          fields: [],
        },
      ],
    },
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
  state.favourite.mockClear();
  state.mark.mockClear();
  void act(() => {
    root.render(null);
  });
});

function book(
  progress: { progression: number; finished: boolean } | null,
  favourite = false,
): WebPublicationDetail {
  return {
    card: {
      id: 7,
      title: 'Dune',
      authors: [{ id: 1, name: 'Frank Herbert' }],
      progress: progress === null ? null : { ...progress, modified: '2026-01-01T00:00:00Z' },
    },
    readers: { epub: true, pages: false, pdf: false, audio: true },
    favourite,
  } as unknown as WebPublicationDetail;
}

function render(detail: WebPublicationDetail, admin = false): void {
  void act(() => {
    root.render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter>
          <BookActions detail={detail} admin={admin} />
        </MemoryRouter>
      </QueryClientProvider>,
    );
  });
}

function button(label: string): HTMLButtonElement | undefined {
  return [...host.querySelectorAll<HTMLButtonElement>('button')].find(
    (element) => element.textContent === label,
  );
}

describe('BookActions', () => {
  it('resumes from the reading progress and offers the other formats', () => {
    render(book({ progression: 0.42, finished: false }));
    const links = [...host.querySelectorAll('a')];
    expect(links[0]?.textContent).toContain('Resume');
    expect(links[0]?.textContent).toContain('42% read');
    expect(links[0]?.getAttribute('href')).toBe('/books/7/read?as=epub');
    expect(links[1]?.textContent).toBe('Listen');
    expect(button('Mark as read')).toBeDefined();
    expect(button('Mark as unread')).toBeDefined();
  });

  it('only offers the progress actions that change something', () => {
    render(book(null));
    expect(button('Mark as read')).toBeDefined();
    expect(button('Mark as unread')).toBeUndefined();

    render(book({ progression: 1, finished: true }));
    expect(host.querySelector('a')?.textContent).toBe('ReadFinished');
    expect(button('Mark as read')).toBeUndefined();
    expect(button('Mark as unread')).toBeDefined();
  });

  it('toggles the favourite and exposes its state', () => {
    render(book(null, true));
    const favourite = button('Favourite');
    expect(favourite?.getAttribute('aria-pressed')).toBe('true');
    void act(() => {
      favourite?.click();
    });
    expect(state.favourite).toHaveBeenCalledWith(false);
  });

  it('shows the admin actions only to admins', () => {
    render(book(null));
    expect(host.querySelector('a[href="/admin/publications/7"]')).toBeNull();
    expect(button('Delete book')).toBeUndefined();

    render(book(null), true);
    expect(host.querySelector('a[href="/admin/publications/7"]')).not.toBeNull();
    expect(button('Fix match')).toBeDefined();
    expect(button('Delete book')).toBeDefined();
    expect(host.querySelector('[aria-label="More actions"]')).not.toBeNull();
  });

  it('confirms an applied match below the dock without reflowing its items', () => {
    render(book(null), true);
    void act(() => {
      button('Fix match')?.click();
    });
    void act(() => {
      button('Use this match')?.click();
    });
    const dock = host.querySelector('[role="group"]');
    expect(dock?.querySelector('[role="status"]')).toBeNull();
    const status = [...host.querySelectorAll('[role="status"]')].find(
      (element) => element.textContent === 'Match applied',
    );
    expect(status).toBeDefined();
    expect(dock?.contains(status ?? null)).toBe(false);
    expect(dock?.contains(button('Delete book') ?? null)).toBe(true);
  });
});
