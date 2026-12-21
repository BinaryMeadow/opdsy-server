import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ErrorMessage } from '../components/Feedback';
import { formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { useFolderFavourite, useFolders, useWebLibraries } from './api';
import styles from './browse.module.css';
import book from './book.module.css';
import { FavouriteBadge, FolderCard } from './Cards';
import lib from './library.module.css';
import { ReadBadge } from './ReadBadge';
import type { BrowseState } from './query';
import { activeFilters, browseParams } from './query';
import type { WebFolder, WebLibrarySummary } from './types';

const VISIBLE = 24;

function search(state: BrowseState, folder: string | null): { search: string } {
  return { search: browseParams({ ...state, folder, page: 1 }).toString() };
}

interface CrumbsProps {
  state: BrowseState;
  root: string;
}

function Crumbs({ state, root }: CrumbsProps): ReactNode {
  const segments = state.folder?.split('/') ?? [];
  const crumbs = [
    { name: root, path: null },
    ...segments.map((name, index) => ({ name, path: segments.slice(0, index + 1).join('/') })),
  ];
  return (
    <ol className={styles.crumbs}>
      {crumbs.map((crumb, index) => {
        const current = index === crumbs.length - 1;
        return (
          <li key={crumb.path ?? ''} className={styles.crumb}>
            {index > 0 ? <Icon name="chevron" size={14} className={styles.crumbSeparator} /> : null}
            {current ? (
              <span aria-current="page">{crumb.name}</span>
            ) : (
              <Link to={search(state, crumb.path)}>{crumb.name}</Link>
            )}
          </li>
        );
      })}
    </ol>
  );
}

interface ListProps {
  state: BrowseState;
  folders: readonly WebFolder[];
  searching?: boolean;
}

function parentPath(state: BrowseState, folder: WebFolder): string {
  const parent = folder.path.slice(0, Math.max(0, folder.path.lastIndexOf('/')));
  const base = state.folder ?? '';
  return base !== '' && parent.startsWith(base) ? parent.slice(base.length + 1) : parent;
}

function FolderList({ state, folders, searching = false }: ListProps): ReactNode {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  const shown = all ? folders : folders.slice(0, VISIBLE);
  return (
    <>
      <ul className={styles.folderList}>
        {shown.map((folder) => {
          const parent = searching ? parentPath(state, folder) : '';
          return (
            <li key={folder.path}>
              <Link
                className={styles.folderTile}
                to={search({ ...state, q: '' }, folder.path)}
                aria-label={t('library.folders.open', {
                  name: parent === '' ? folder.name : `${parent}/${folder.name}`,
                  count: folder.count,
                })}
              >
                <Icon name="folder" size={18} />
                <span className={styles.folderName}>
                  {folder.name}
                  {parent === '' ? null : <span className={styles.folderParent}>{parent}</span>}
                </span>
                {folder.read === true ? <ReadBadge small /> : null}
                {folder.favourite === true ? <FavouriteBadge small /> : null}
                <span className={lib.count}>{formatNumber(folder.count)}</span>
              </Link>
            </li>
          );
        })}
      </ul>
      {folders.length > VISIBLE ? (
        <button
          type="button"
          className={styles.more}
          onClick={() => {
            setAll(!all);
          }}
        >
          {all ? t('library.folders.fewer') : t('library.folders.all', { count: folders.length })}
        </button>
      ) : null}
    </>
  );
}

interface FavouriteFolderProps {
  libraryId: number;
  path: string;
  favourite: boolean;
}

function FavouriteFolderButton({ libraryId, path, favourite }: FavouriteFolderProps): ReactNode {
  const { t } = useTranslation();
  const mutation = useFolderFavourite(libraryId, path);
  return (
    <>
      <button
        type="button"
        className={ui.button}
        aria-pressed={favourite}
        disabled={mutation.isPending}
        onClick={() => {
          mutation.mutate(!favourite);
        }}
      >
        <Icon name="heart" size={18} className={favourite ? book.favourited : undefined} />
        {favourite ? t('library.folders.unfavourite') : t('library.folders.favourite')}
      </button>
      {mutation.isError ? <ErrorMessage error={mutation.error} /> : null}
    </>
  );
}

interface FolderView {
  library: WebLibrarySummary | undefined;
  folders: readonly WebFolder[];
  favourite: boolean | null;
  enabled: boolean;
  browsing: boolean;
  searching: boolean;
  ready: boolean;
}

function onlyLibrary(state: BrowseState, q: string): boolean {
  const filters = activeFilters(state);
  return q === '' && filters.length === 1 && filters[0] === 'library';
}

export function useFolderView(state: BrowseState): FolderView {
  const libraries = useWebLibraries(state.library !== null);
  const library = libraries.data?.find((item) => item.id === state.library);
  const enabled = library !== undefined && library.organisation !== 'Managed';
  const q = state.q.trim();
  const folders = useFolders(library?.id ?? 0, state.folder ?? '', enabled, q);
  const browsing = enabled && onlyLibrary(state, q);
  return {
    library,
    folders: folders.data?.folders ?? [],
    favourite: folders.data?.favourite ?? null,
    enabled,
    browsing,
    searching: enabled && q !== '',
    ready: state.library === null || libraries.data !== undefined || libraries.isError,
  };
}

function FolderGrid({ state, folders }: ListProps): ReactNode {
  return (
    <ul className={lib.grid}>
      {folders.map((folder) => (
        <li key={folder.path}>
          <FolderCard
            name={folder.name}
            count={folder.count}
            cover={folder.cover}
            favourite={folder.favourite === true}
            read={folder.read === true}
            to={search(state, folder.path)}
          />
        </li>
      ))}
    </ul>
  );
}

export function FolderBar({ state, view }: { state: BrowseState; view: FolderView }): ReactNode {
  const { t } = useTranslation();
  const { library, folders, enabled, browsing, searching, favourite } = view;
  if (!enabled || library === undefined || (folders.length === 0 && state.folder === null)) {
    return null;
  }
  let list: ReactNode = null;
  if (folders.length > 0) {
    list = browsing ? (
      <FolderGrid state={state} folders={folders} />
    ) : (
      <FolderList
        key={`${state.folder ?? ''}\n${state.q.trim()}`}
        state={state}
        folders={folders}
        searching={searching}
      />
    );
  }
  return (
    <nav className={styles.folders} aria-label={t('library.folders.label')}>
      <div className={styles.folderHeader}>
        <Crumbs state={state} root={library.name} />
        {favourite === null ? null : (
          <FavouriteFolderButton
            libraryId={library.id}
            path={state.folder ?? ''}
            favourite={favourite}
          />
        )}
      </div>
      {list}
    </nav>
  );
}
