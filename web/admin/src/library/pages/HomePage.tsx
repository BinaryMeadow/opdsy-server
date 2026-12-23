import type { ReactNode } from 'react';
import { Fragment } from 'react';
import { useTranslation } from 'react-i18next';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { useHome } from '../api';
import { RandomBackdrop } from '../Backdrop';
import { FolderCard, Shelf } from '../Cards';
import { LibraryPage } from '../LibraryPage';
import { RecommendedShelf } from '../Recommended';
import type { WebFavouriteFolder, WebHome, WebShelf } from '../types';

export function folderLink(folder: WebFavouriteFolder): string {
  const params = new URLSearchParams({ library: String(folder.libraryId) });
  if (folder.path !== '') {
    params.set('folder', folder.path);
  }
  return `/browse?${params.toString()}`;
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
  if (shelf.collectionId !== undefined && shelf.collectionId !== null) {
    return `/collections/${String(shelf.collectionId)}`;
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

function homeCovers(data: WebHome | undefined): (string | null)[] {
  if (data === undefined) {
    return [];
  }
  return [
    ...data.shelves.flatMap((shelf) => shelf.items.map((card) => card.cover)),
    ...data.folders.map((folder) => folder.cover),
  ];
}

/** Index of the shelf that Recommended follows, or -1 to show it first. */
export function recommendedAfter(shelves: readonly WebShelf[]): number {
  const favourites = shelves.findIndex((shelf) => shelf.key === 'favourites');
  if (favourites >= 0) {
    return favourites;
  }
  return shelves.findIndex((shelf) => shelf.key === 'continue');
}

export function HomePage(): ReactNode {
  const { t } = useTranslation();
  const home = useHome();
  const title = useShelfTitle();
  return (
    <LibraryPage title={t('nav.home')} hideHeading>
      <RandomBackdrop area="home" covers={homeCovers(home.data)} />
      <QueryState query={home} lines={6}>
        {(data) =>
          data.shelves.length === 0 ? (
            <EmptyState
              icon="library"
              title={t('library.home.emptyTitle')}
              message={t('library.home.emptyMessage')}
            />
          ) : (
            data.shelves.map((shelf, index, shelves) => (
              <Fragment
                key={`${shelf.key}-${String(shelf.libraryId)}-${String(shelf.collectionId)}`}
              >
                {index === 0 && recommendedAfter(shelves) === -1 ? <RecommendedShelf /> : null}
                <Shelf
                  title={title(shelf)}
                  to={shelfLink(shelf)}
                  total={shelf.total}
                  cards={shelf.items}
                  leading={
                    shelf.key === 'favourites'
                      ? data.folders.map((folder) => (
                          <FolderCard
                            key={`${String(folder.libraryId)}/${folder.path}`}
                            name={folder.name}
                            count={folder.count}
                            cover={folder.cover}
                            favourite
                            read={folder.read === true}
                            to={folderLink(folder)}
                          />
                        ))
                      : []
                  }
                />
                {index === recommendedAfter(shelves) ? <RecommendedShelf /> : null}
              </Fragment>
            ))
          )
        }
      </QueryState>
    </LibraryPage>
  );
}
