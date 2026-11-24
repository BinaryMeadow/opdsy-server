import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { formatNumber } from '../../components/format';
import { Icon } from '../../components/Icon';
import { Link } from 'react-router';
import { useHome } from '../api';
import browse from '../browse.module.css';
import { FavouriteBadge, Shelf } from '../Cards';
import lib from '../library.module.css';
import { LibraryPage } from '../LibraryPage';
import type { WebFavouriteFolder, WebShelf } from '../types';

export function folderLink(folder: WebFavouriteFolder): string {
  const params = new URLSearchParams({ library: String(folder.libraryId) });
  if (folder.path !== '') {
    params.set('folder', folder.path);
  }
  return `/browse?${params.toString()}`;
}

function FavouriteFolders({ folders }: { folders: readonly WebFavouriteFolder[] }): ReactNode {
  const { t } = useTranslation();
  if (folders.length === 0) {
    return null;
  }
  return (
    <ul className={browse.folderList} aria-label={t('library.home.favouriteFolders')}>
      {folders.map((folder) => (
        <li key={`${String(folder.libraryId)}/${folder.path}`}>
          <Link
            className={browse.folderTile}
            to={folderLink(folder)}
            aria-label={t('library.folders.open', { name: folder.name, count: folder.count })}
          >
            <Icon name="folder" size={18} />
            <span className={browse.folderName}>{folder.name}</span>
            <FavouriteBadge small />
            <span className={lib.count}>{formatNumber(folder.count)}</span>
          </Link>
        </li>
      ))}
    </ul>
  );
}

function shelfLink(shelf: WebShelf): string {
  if (shelf.key === 'continue') {
    return '/browse?status=reading';
  }
  if (shelf.key === 'favourites') {
    return '/browse?favourite=true';
  }
  if (shelf.key === 'recent') {
    return '/browse?sort=added';
  }
  return shelf.libraryId === null ? '/browse' : `/browse?library=${String(shelf.libraryId)}`;
}

function useShelfTitle(): (shelf: WebShelf) => string {
  const { t } = useTranslation();
  return (shelf) => {
    if (shelf.key === 'continue') {
      return t('library.home.continue');
    }
    if (shelf.key === 'favourites') {
      return t('library.home.favourites');
    }
    if (shelf.key === 'recent') {
      return t('library.home.recent');
    }
    return shelf.title;
  };
}

export function HomePage(): ReactNode {
  const { t } = useTranslation();
  const home = useHome();
  const title = useShelfTitle();
  return (
    <LibraryPage title={t('nav.home')} hideHeading>
      <QueryState query={home} lines={6}>
        {(data) =>
          data.shelves.length === 0 ? (
            <EmptyState
              icon="library"
              title={t('library.home.emptyTitle')}
              message={t('library.home.emptyMessage')}
            />
          ) : (
            data.shelves.map((shelf) => (
              <Shelf
                key={`${shelf.key}-${String(shelf.libraryId)}`}
                title={title(shelf)}
                to={shelfLink(shelf)}
                total={shelf.total}
                cards={shelf.items}
              >
                {shelf.key === 'favourites' ? <FavouriteFolders folders={data.folders} /> : null}
              </Shelf>
            ))
          )
        }
      </QueryState>
    </LibraryPage>
  );
}
