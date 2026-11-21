import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { useSession } from '../../api/session';
import { useHome } from '../api';
import { Shelf } from '../Cards';
import { LibraryPage } from '../LibraryPage';
import type { WebShelf } from '../types';

function shelfLink(shelf: WebShelf): string {
  if (shelf.key === 'continue') {
    return '/browse?status=reading';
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
    if (shelf.key === 'recent') {
      return t('library.home.recent');
    }
    return shelf.title;
  };
}

export function HomePage(): ReactNode {
  const { t } = useTranslation();
  const home = useHome();
  const session = useSession();
  const title = useShelfTitle();
  return (
    <LibraryPage
      eyebrow={t('library.home.eyebrow')}
      title={t('library.home.title', { name: session.data?.userName ?? '' })}
    >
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
              />
            ))
          )
        }
      </QueryState>
    </LibraryPage>
  );
}
