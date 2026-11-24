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
import { FavouriteBadge, KindBadge } from './Cards';
import lib from './library.module.css';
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
}

function FolderList({ state, folders }: ListProps): ReactNode {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  const shown = all ? folders : folders.slice(0, VISIBLE);
  return (
    <>
      <ul className={styles.folderList}>
        {shown.map((folder) => (
          <li key={folder.path}>
            <Link
              className={styles.folderTile}
              to={search(state, folder.path)}
              aria-label={t('library.folders.open', { name: folder.name, count: folder.count })}
            >
              <Icon name="folder" size={18} />
              <span className={styles.folderName}>{folder.name}</span>
              {folder.favourite === true ? <FavouriteBadge small /> : null}
              <span className={lib.count}>{formatNumber(folder.count)}</span>
            </Link>
          </li>
        ))}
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

export interface FolderView {
  library: WebLibrarySummary | undefined;
  folders: readonly WebFolder[];
  favourite: boolean | null;
  enabled: boolean;
  browsing: boolean;
  ready: boolean;
}

export function useFolderView(state: BrowseState): FolderView {
  const libraries = useWebLibraries(state.library !== null);
  const library = libraries.data?.find((item) => item.id === state.library);
  const enabled = library !== undefined && library.organisation !== 'Managed';
  const folders = useFolders(library?.id ?? 0, state.folder ?? '', enabled);
  const filters = activeFilters(state);
  const browsing =
    enabled && state.q.trim() === '' && filters.length === 1 && filters[0] === 'library';
  return {
    library,
    folders: folders.data?.folders ?? [],
    favourite: folders.data?.favourite ?? null,
    enabled,
    browsing,
    ready: state.library === null || libraries.data !== undefined || libraries.isError,
  };
}

function FolderCover({ folder }: { folder: WebFolder }): ReactNode {
  const [failed, setFailed] = useState(false);
  return (
    <div className={lib.cover}>
      {folder.cover === null || failed ? (
        <div className={lib.placeholder} aria-hidden="true">
          <span className={lib.placeholderTitle}>{folder.name}</span>
        </div>
      ) : (
        <img
          src={folder.cover}
          alt=""
          loading="lazy"
          decoding="async"
          onError={() => {
            setFailed(true);
          }}
        />
      )}
      <KindBadge kind="folder" />
      {folder.favourite === true ? <FavouriteBadge /> : null}
    </div>
  );
}

function FolderGrid({ state, folders }: ListProps): ReactNode {
  const { t } = useTranslation();
  return (
    <ul className={lib.grid}>
      {folders.map((folder) => (
        <li key={folder.path}>
          <article className={lib.card}>
            <Link
              to={search(state, folder.path)}
              className={lib.cardLink}
              aria-label={t('library.folders.open', { name: folder.name, count: folder.count })}
            >
              <FolderCover folder={folder} />
              <h3 className={lib.cardTitle}>{folder.name}</h3>
            </Link>
            <p className={lib.cardMeta}>{t('library.browse.total', { count: folder.count })}</p>
          </article>
        </li>
      ))}
    </ul>
  );
}

export function FolderBar({ state, view }: { state: BrowseState; view: FolderView }): ReactNode {
  const { t } = useTranslation();
  const { library, folders, enabled, browsing, favourite } = view;
  if (!enabled || library === undefined || (folders.length === 0 && state.folder === null)) {
    return null;
  }
  let list: ReactNode = null;
  if (folders.length > 0) {
    list = browsing ? (
      <FolderGrid state={state} folders={folders} />
    ) : (
      <FolderList key={state.folder ?? ''} state={state} folders={folders} />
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
