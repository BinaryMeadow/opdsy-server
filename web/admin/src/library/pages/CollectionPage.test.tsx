import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter, Route, Routes } from 'react-router';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import type { WebCollectionDetail } from '../types';
import { CollectionPage } from './CollectionPage';

const detail = vi.hoisted(() => ({ total: 2 }));

vi.mock('../api', () => ({
  useCollection: () => ({
    data: {
      id: 10,
      name: 'To read next',
      description: null,
      updatedAt: '2026-12-25T00:00:00Z',
      showOnHome: false,
      order: 'position',
      items: [],
      total: detail.total,
    } as unknown as WebCollectionDetail,
    isPending: false,
    isError: false,
  }),
}));

vi.mock('../collectionsApi', () => ({
  COLLECTION_LIMITS: { name: 60, description: 280, idsPerRequest: 500 },
  useCollectionAction: () => ({
    mutate: vi.fn(),
    reset: vi.fn(),
    isPending: false,
    isError: false,
    error: null,
  }),
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

async function render(): Promise<void> {
  await act(async () => {
    root.render(
      <MemoryRouter initialEntries={['/collections/10']}>
        <Routes>
          <Route path="/collections/:id" element={<CollectionPage />} />
        </Routes>
      </MemoryRouter>,
    );
    await Promise.resolve();
  });
}

function header(): string[] {
  const edit = [...host.querySelectorAll('button')].find((b) => b.textContent === 'Edit');
  return [...(edit?.parentElement?.querySelectorAll(':scope > button') ?? [])].map(
    (b) => b.textContent,
  );
}

beforeAll(async () => {
  await initialiseI18n('en-GB');
});

afterEach(async () => {
  await act(async () => {
    root.render(null);
    await Promise.resolve();
  });
});

describe('CollectionPage header', () => {
  it('puts Select next to Edit and hides it while selecting', async () => {
    detail.total = 2;
    await render();
    expect(header()).toEqual(['Edit', 'Select', 'Delete']);
    const select = [...host.querySelectorAll('button')].find((b) => b.textContent === 'Select');
    await act(async () => {
      select?.click();
      await Promise.resolve();
    });
    expect(header()).toEqual(['Edit', 'Delete']);
  });

  it('has no Select for an empty collection', async () => {
    detail.total = 0;
    await render();
    expect(header()).toEqual(['Edit', 'Delete']);
  });
});
