import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterAll, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import type { WebCollectionSummary } from '../types';
import { CollectionsPage } from './CollectionsPage';

function summary(
  fields: Pick<WebCollectionSummary, 'id' | 'name' | 'count' | 'cover'> &
    Partial<WebCollectionSummary>,
): WebCollectionSummary {
  return {
    description: null,
    coverPublicationId: fields.count === 0 ? null : fields.id * 10,
    updatedAt: '2026-12-25T00:00:00Z',
    showOnHome: false,
    homeOrder: null,
    covers: null,
    ...fields,
  };
}

vi.mock('../api', () => ({
  useCollections: () => ({
    data: [
      summary({
        id: 1,
        name: 'Summer reading',
        count: 3,
        cover: '/first.jpg',
        covers: ['/first.jpg', '/second.jpg', '/third.jpg'],
      }),
      summary({ id: 2, name: 'No pictures', count: 1, cover: null }),
      summary({ id: 3, name: 'Book club', count: 0, cover: null }),
    ],
    isPending: false,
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

beforeAll(async () => {
  await initialiseI18n('en-GB');
  await act(async () => {
    root.render(
      <MemoryRouter>
        <CollectionsPage />
      </MemoryRouter>,
    );
    await Promise.resolve();
  });
});

afterAll(async () => {
  await act(async () => {
    root.unmount();
    await Promise.resolve();
  });
});

function card(name: string): HTMLElement {
  const heading = [...host.querySelectorAll('h3')].find((h) => h.textContent === name);
  const item = heading?.closest('li');
  if (!item) {
    throw new Error(`No card for ${name}`);
  }
  return item;
}

describe('CollectionsPage cards', () => {
  it('shows only the first book cover', () => {
    const images = [...card('Summer reading').querySelectorAll('img')].map((img) =>
      img.getAttribute('src'),
    );
    expect(images).toEqual(['/first.jpg']);
    expect(card('Summer reading').textContent).toContain('3 books');
  });

  it('shows the name when the first book has no cover', () => {
    const item = card('No pictures');
    expect(item.querySelector('img')).toBeNull();
    expect(item.textContent).toContain('No picturesNo pictures');
  });

  it('marks an empty collection', () => {
    const item = card('Book club');
    expect(item.querySelector('img')).toBeNull();
    expect(item.textContent).toContain('No books yet');
  });
});
