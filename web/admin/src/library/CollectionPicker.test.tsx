import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/client';
import { initialiseI18n } from '../i18n';
import type { CollectionAction } from './collectionsApi';
import { CollectionFormDialog } from './CollectionFormDialog';
import { PickerBody } from './PickerBody';
import type { WebCollectionSummary, WebPublicationDetail } from './types';

interface MutateOptions {
  onSuccess?: (result: unknown) => void;
  onSettled?: () => void;
}

const state = vi.hoisted(() => ({
  error: null as Error | null,
  favourite: vi.fn(),
  mutate: vi.fn(),
}));

function summary(id: number, name: string, count = 0): WebCollectionSummary {
  return {
    id,
    name,
    description: null,
    count,
    coverPublicationId: null,
    cover: null,
    updatedAt: '2026-12-21T00:00:00Z',
    showOnHome: false,
    homeOrder: null,
    covers: null,
  };
}

vi.mock('./api', () => ({
  useCollections: () => ({
    data: [summary(1, 'Summer reading', 3), summary(2, 'Book club')],
    isSuccess: true,
  }),
  useFavourite: () => ({
    mutate: state.favourite,
    isPending: false,
    isError: false,
    error: null,
  }),
}));

vi.mock('./collectionsApi', () => ({
  COLLECTION_LIMITS: { name: 60, description: 280, idsPerRequest: 500 },
  useCollectionMemberships: () => ({
    data: [
      { id: 1, name: 'Summer reading', contains: true },
      { id: 2, name: 'Book club', contains: false },
    ],
  }),
  useCollectionAction: () => ({
    mutate: state.mutate,
    reset: vi.fn(),
    isPending: false,
    isError: state.error !== null,
    error: state.error,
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
  state.mutate.mockReset();
  state.favourite.mockReset();
  state.error = null;
  void act(() => {
    root.render(null);
  });
});

const detail = {
  card: { id: 7, title: 'Dune' },
  favourite: false,
} as unknown as WebPublicationDetail;

function succeed(result: unknown = null): void {
  state.mutate.mockImplementation((_action: CollectionAction, options?: MutateOptions) => {
    options?.onSuccess?.(result);
    options?.onSettled?.();
  });
}

function click(element: Element | null | undefined): void {
  void act(() => {
    (element as HTMLElement).click();
  });
}

function type(input: HTMLInputElement | null, value: string): void {
  void act(() => {
    const descriptor = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
    descriptor?.set?.call(input, value);
    if (input === null) {
      return;
    }
    input.dispatchEvent(new Event('input', { bubbles: true }));
  });
}

function button(label: string): HTMLButtonElement | undefined {
  return [...host.querySelectorAll<HTMLButtonElement>('button')].find(
    (item) => item.textContent.trim() === label,
  );
}

function checkbox(label: string): HTMLInputElement {
  const row = [...host.querySelectorAll('label')].find((item) => item.textContent.includes(label));
  const input = row?.querySelector('input');
  if (input === null || input === undefined) {
    throw new Error(`No checkbox for ${label}`);
  }
  return input;
}

function renderPicker(): void {
  void act(() => {
    root.render(<PickerBody detail={detail} titleId="picker" onClose={vi.fn()} />);
  });
}

describe('PickerBody', () => {
  it('ticks the collections that already hold the book, with Favourites first', () => {
    renderPicker();
    const labels = [...host.querySelectorAll('li')].map((item) => item.textContent);
    expect(labels[0]).toContain('Favourites');
    expect(checkbox('Summer reading').checked).toBe(true);
    expect(checkbox('Book club').checked).toBe(false);
  });

  it('adds and removes the book when a row is toggled, then offers undo', () => {
    succeed();
    renderPicker();
    click(checkbox('Book club'));
    expect(state.mutate.mock.calls[0]?.[0]).toEqual({
      kind: 'add',
      id: 2,
      publicationIds: [7],
    });
    expect(host.textContent).toContain('Added to Book club.');

    click(button('Undo'));
    expect(state.mutate.mock.calls[1]?.[0]).toEqual({
      kind: 'remove',
      id: 2,
      publicationIds: [7],
    });
    expect(host.textContent).toContain('Change undone.');

    click(checkbox('Summer reading'));
    expect(state.mutate.mock.calls[2]?.[0]).toMatchObject({ kind: 'remove', id: 1 });
  });

  it('toggles Favourites through the favourite endpoint, not a collection', () => {
    renderPicker();
    click(checkbox('Favourites'));
    expect(state.favourite).toHaveBeenCalledWith(true);
    expect(state.mutate).not.toHaveBeenCalled();
  });

  it('drops the previous Undo when Favourites is toggled', () => {
    succeed();
    renderPicker();
    click(checkbox('Book club'));
    expect(host.textContent).toContain('Undo');
    click(checkbox('Favourites'));
    expect(host.textContent).not.toContain('Undo');
  });

  it('creates a collection with the book in it, and undo deletes it', () => {
    succeed(summary(9, 'Holiday'));
    renderPicker();
    click(button('New collection'));
    const input = host.querySelector<HTMLInputElement>('form input');
    type(input, '  Holiday ');
    click(button('Create and add'));
    expect(state.mutate.mock.calls[0]?.[0]).toEqual({
      kind: 'create',
      fields: { name: 'Holiday', description: null, showOnHome: false },
      publicationIds: [7],
    });
    click(button('Undo'));
    expect(state.mutate.mock.calls[1]?.[0]).toEqual({ kind: 'delete', id: 9 });
  });
});

describe('CollectionFormDialog', () => {
  function renderForm(collection: WebCollectionSummary | null = null): void {
    void act(() => {
      root.render(<CollectionFormDialog open collection={collection} onClose={vi.fn()} />);
    });
  }

  it('requires a name and caps both fields at the server limits', () => {
    renderForm();
    const name = host.querySelector<HTMLInputElement>('input[type="text"], input:not([type])');
    const description = host.querySelector('textarea');
    expect(name?.maxLength).toBe(60);
    expect(description?.maxLength).toBe(280);
    click(button('Create collection'));
    expect(state.mutate).not.toHaveBeenCalled();
    expect(host.textContent).toContain('Enter a name for the collection.');
  });

  it('sends trimmed fields and a null description when blank', () => {
    renderForm(summary(4, 'Old name'));
    const name = host.querySelector<HTMLInputElement>('input[type="text"], input:not([type])');
    type(name, ' New name ');
    click(button('Save changes'));
    expect(state.mutate.mock.calls[0]?.[0]).toEqual({
      kind: 'update',
      id: 4,
      fields: { name: 'New name', description: null, showOnHome: false },
    });
  });

  it('shows a duplicate name conflict against the name field', () => {
    state.error = new ApiError(409, 'Conflict');
    renderForm();
    expect(host.textContent).toContain('You already have a collection with this name.');
  });
});
