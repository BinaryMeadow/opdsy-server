import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { FacetSearch } from './FacetOptions';
import { parseBrowse } from './query';
import type { WebFacetValue } from './types';

const get = vi.hoisted(() => vi.fn<(path: string) => Promise<unknown>>());

vi.mock('../api/client', () => ({
  api: { get },
  ApiError: class extends Error {},
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

const TOTAL = 130;
const authors: WebFacetValue[] = Array.from({ length: TOTAL }, (_, index) => ({
  value: String(index + 1),
  label: `Author ${String(index + 1).padStart(3, '0')}`,
  count: TOTAL - index,
}));

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  get.mockReset();
  void act(() => {
    root.render(null);
  });
});

function render(): void {
  get.mockImplementation((path: string) => {
    const params = new URL(path, 'http://localhost').searchParams;
    const skip = Number(params.get('skip'));
    const take = Number(params.get('take'));
    return Promise.resolve(authors.slice(skip, skip + take));
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  void act(() => {
    root.render(
      <QueryClientProvider client={client}>
        <FacetSearch
          kind="author"
          state={parseBrowse(new URLSearchParams())}
          values={authors.slice(0, 50)}
          active={null}
          onPick={() => undefined}
        />
      </QueryClientProvider>,
    );
  });
}

function options(): number {
  return host.querySelectorAll('li > button').length;
}

function button(label: string): HTMLButtonElement | undefined {
  return [...host.querySelectorAll<HTMLButtonElement>('button')].find(
    (node) => node.textContent === label,
  );
}

async function click(label: string): Promise<void> {
  await act(async () => {
    button(label)?.click();
    await vi.waitFor(() => {
      expect(get.mock.results.every((result) => result.type === 'return')).toBe(true);
    });
  });
}

describe('FacetSearch', () => {
  it('pages through every value 50 at a time and collapses again', async () => {
    render();
    expect(options()).toBe(8);

    await click('Show more');
    expect(options()).toBe(50);
    expect(get).not.toHaveBeenCalled();

    await click('Show more');
    await vi.waitFor(() => {
      expect(options()).toBe(100);
    });
    expect(get).toHaveBeenLastCalledWith(
      expect.stringMatching(/\/facets\/author\?.*skip=50&take=50/),
    );

    await click('Show more');
    await vi.waitFor(() => {
      expect(options()).toBe(TOTAL);
    });
    expect(get).toHaveBeenLastCalledWith(expect.stringMatching(/skip=100&take=50/));
    expect(button('Show more')).toBeUndefined();

    await click('Show fewer');
    expect(options()).toBe(8);
  });
});
