import type { ReactNode } from 'react';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { BrowseToolbar } from './BrowseToolbar';
import { FolderBar, useFolderView } from './FolderBar';
import type { BrowseState } from './query';
import { parseBrowse } from './query';
import type { WebFolder } from './types';

const state = vi.hoisted(() => ({
  folders: vi.fn(),
}));

vi.mock('./api', () => ({
  useWebLibraries: () => ({
    data: [{ id: 3, name: 'Books', count: 4, kind: 'Books', organisation: 'Filesystem' }],
  }),
  useFolders: (...args: unknown[]) => {
    state.folders(...args);
    const folders: WebFolder[] = [
      { name: 'Batman', path: 'Comics/DC/Batman', count: 2, cover: null },
      { name: 'Batman Begins', path: 'Novels/Batman Begins', count: 1, cover: null },
    ];
    return { data: { libraryId: 3, path: '', folders, favourite: null } };
  },
  useFolderFavourite: () => ({ mutate: vi.fn(), isPending: false, isError: false, error: null }),
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  state.folders.mockClear();
  void act(() => {
    root.render(null);
  });
});

function Bar({ browse }: { browse: BrowseState }): ReactNode {
  return <FolderBar state={browse} view={useFolderView(browse)} />;
}

function render(node: ReactNode): void {
  void act(() => {
    root.render(<MemoryRouter>{node}</MemoryRouter>);
  });
}

function tiles(): { label: string | null; href: string | null; text: string | null }[] {
  return [...host.querySelectorAll('nav li a[aria-label]')].map((link) => ({
    label: link.getAttribute('aria-label'),
    href: link.getAttribute('href'),
    text: link.textContent,
  }));
}

describe('FolderBar search', () => {
  it('asks for folders matching the search and shows where each one is', () => {
    render(<Bar browse={parseBrowse(new URLSearchParams('library=3&q=%20batman%20'))} />);

    expect(state.folders).toHaveBeenLastCalledWith(3, '', true, 'batman');
    expect(tiles()).toEqual([
      {
        label: 'Open folder Comics/DC/Batman, 2 books',
        href: '/?library=3&folder=Comics%2FDC%2FBatman',
        text: 'BatmanComics/DC2',
      },
      {
        label: 'Open folder Novels/Batman Begins, 1 book',
        href: '/?library=3&folder=Novels%2FBatman+Begins',
        text: 'Batman BeginsNovels1',
      },
    ]);
  });

  it('shows the location relative to the current folder', () => {
    render(<Bar browse={parseBrowse(new URLSearchParams('library=3&folder=Comics&q=batman'))} />);

    expect(state.folders).toHaveBeenLastCalledWith(3, 'Comics', true, 'batman');
    expect(tiles()[0]?.label).toBe('Open folder DC/Batman, 2 books');
  });

  it('lists subfolders without a location when not searching', () => {
    render(<Bar browse={parseBrowse(new URLSearchParams('library=3&format=epub'))} />);

    expect(state.folders).toHaveBeenLastCalledWith(3, '', true, '');
    expect(tiles()[0]?.text).toBe('Batman2');
  });

  it('mentions folders in the search placeholder of a folder library', () => {
    const placeholder = (folders: boolean): string | null => {
      render(
        <BrowseToolbar
          state={parseBrowse(new URLSearchParams('library=3'))}
          total={undefined}
          filtersOpen={false}
          filtersId="filters"
          folders={folders}
          onChange={vi.fn()}
          onToggleFilters={vi.fn()}
        />,
      );
      return host.querySelector('input[type="search"]')?.getAttribute('placeholder') ?? null;
    };

    expect(placeholder(true)).toBe('Search folders, titles, authors');
    expect(placeholder(false)).toBe('Search titles, authors, series');
  });
});
