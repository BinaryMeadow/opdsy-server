import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import { useFolders, useWebLibraries } from './api';
import styles from './browse.module.css';
import lib from './library.module.css';
import type { BrowseState } from './query';
import { browseParams } from './query';
import type { WebFolder } from './types';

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

export function FolderBar({ state }: { state: BrowseState }): ReactNode {
  const { t } = useTranslation();
  const libraries = useWebLibraries(state.library !== null);
  const library = libraries.data?.find((item) => item.id === state.library);
  const enabled = library !== undefined && library.organisation !== 'Managed';
  const folders = useFolders(library?.id ?? 0, state.folder ?? '', enabled);
  const children = folders.data?.folders ?? [];
  if (!enabled || (children.length === 0 && state.folder === null)) {
    return null;
  }
  return (
    <nav className={styles.folders} aria-label={t('library.folders.label')}>
      <Crumbs state={state} root={library.name} />
      {children.length > 0 ? (
        <FolderList key={state.folder ?? ''} state={state} folders={children} />
      ) : null}
    </nav>
  );
}
