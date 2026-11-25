import type { ReactNode } from 'react';
import { useState } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { Pager } from '../../components/Pager';
import ui from '../../styles/ui.module.css';
import { useAuthor, useCollection, useCollections, useSeries } from '../api';
import { BookGrid, Cover } from '../Cards';
import styles from '../library.module.css';
import { LibraryPage } from '../LibraryPage';
import type { WebCard, WebListing } from '../types';
import { usePageSize } from '../../store/preferences';

interface ListingProps {
  listing: WebListing;
  skip: number;
  take: number;
  onPage: (skip: number) => void;
}

function Listing({ listing, skip, take, onPage }: ListingProps): ReactNode {
  const { t } = useTranslation();
  if (listing.items.length === 0) {
    return (
      <EmptyState
        icon="book"
        title={t('library.listing.emptyTitle')}
        message={t('library.listing.emptyMessage')}
      />
    );
  }
  return (
    <>
      <BookGrid cards={listing.items} />
      <Pager total={listing.total} skip={skip} take={take} onChange={onPage} />
    </>
  );
}

function listingTitle(t: TFunction, name: string | undefined, isError: boolean): string {
  if (name !== undefined) {
    return name;
  }
  return isError ? t('library.listing.unavailableTitle') : t('common.loading');
}

function BrowseLink({ to }: { to: string }): ReactNode {
  const { t } = useTranslation();
  return (
    <Link to={to} className={ui.button}>
      {t('library.listing.filter')}
    </Link>
  );
}

export function SeriesPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const take = usePageSize();
  const [skip, setSkip] = useState(0);
  const query = useSeries(id, skip, take);
  return (
    <LibraryPage
      eyebrow={t('library.series.eyebrow')}
      title={listingTitle(t, query.data?.name, query.isError)}
      description={
        query.data === undefined
          ? undefined
          : t('library.listing.count', { count: query.data.total })
      }
      actions={<BrowseLink to={`/browse?series=${String(id)}&sort=series`} />}
    >
      <QueryState query={query} lines={6}>
        {(listing) => <Listing listing={listing} skip={skip} take={take} onPage={setSkip} />}
      </QueryState>
    </LibraryPage>
  );
}

export function AuthorPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const take = usePageSize();
  const [skip, setSkip] = useState(0);
  const query = useAuthor(id, skip, take);
  const author = query.data;
  return (
    <LibraryPage
      eyebrow={t('library.author.eyebrow')}
      title={listingTitle(t, author?.name, query.isError)}
      description={
        author === undefined ? undefined : t('library.listing.count', { count: author.total })
      }
      actions={<BrowseLink to={`/browse?author=${String(id)}`} />}
    >
      {author?.photo ? <img className={styles.authorPhoto} src={author.photo} alt="" /> : null}
      {author?.biography ? <p className={styles.bio}>{author.biography}</p> : null}
      <QueryState query={query} lines={6}>
        {(listing) => <Listing listing={listing} skip={skip} take={take} onPage={setSkip} />}
      </QueryState>
    </LibraryPage>
  );
}

export function CollectionPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const take = usePageSize();
  const [skip, setSkip] = useState(0);
  const query = useCollection(id, skip, take);
  const collection = query.data;
  return (
    <LibraryPage
      eyebrow={t('library.collections.eyebrow')}
      title={listingTitle(t, collection?.name, query.isError)}
      description={collection?.description ?? undefined}
      actions={<BrowseLink to={`/browse?collection=${String(id)}&view=table`} />}
    >
      <QueryState query={query} lines={6}>
        {(listing) => <Listing listing={listing} skip={skip} take={take} onPage={setSkip} />}
      </QueryState>
    </LibraryPage>
  );
}

function coverCard(id: number, name: string, cover: string | null): WebCard {
  return {
    id,
    title: name,
    authors: [],
    series: null,
    seriesPosition: null,
    formats: [],
    kind: 'collection',
    added: '',
    published: null,
    language: null,
    cover,
    progress: null,
    unavailable: false,
  };
}

export function CollectionsPage(): ReactNode {
  const { t } = useTranslation();
  const query = useCollections();
  return (
    <LibraryPage
      title={t('library.collections.title')}
      description={t('library.collections.description')}
    >
      <QueryState query={query} lines={6}>
        {(collections) =>
          collections.length === 0 ? (
            <EmptyState
              icon="collection"
              title={t('library.collections.emptyTitle')}
              message={t('library.collections.emptyMessage')}
            />
          ) : (
            <ul className={styles.grid}>
              {collections.map((collection) => (
                <li key={collection.id}>
                  <Link to={`/collections/${String(collection.id)}`} className={styles.cardLink}>
                    <Cover card={coverCard(collection.id, collection.name, collection.cover)} />
                    <h3 className={styles.cardTitle}>{collection.name}</h3>
                  </Link>
                  <p className={styles.cardMeta}>
                    {t('library.listing.count', { count: collection.count })}
                  </p>
                </li>
              ))}
            </ul>
          )
        }
      </QueryState>
    </LibraryPage>
  );
}
