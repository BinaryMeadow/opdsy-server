import type { ReactNode } from 'react';
import { Fragment } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { isAdmin, useSession } from '../../api/session';
import { QueryState } from '../../components/Feedback';
import { cx, formatDate, plainText } from '../../components/format';
import ui from '../../styles/ui.module.css';
import { AddToCollection } from '../AddToCollection';
import { Backdrop } from '../Backdrop';
import { BookActions } from '../BookActions';
import { BookDescription } from '../BookDescription';
import { BookFiles } from '../BookFiles';
import { usePublication } from '../api';
import styles from '../book.module.css';
import { Cover } from '../Cards';
import { formatLabels } from '../formats';
import { LibraryPage } from '../LibraryPage';
import { Rating } from '../Rating';
import { SeriesShelf } from '../SeriesShelf';
import type { WebPublicationDetail } from '../types';
import { BookColophon, BookCredits, BookTags } from './BookFacts';

function Progress({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const progress = detail.card.progress;
  if (progress === null) {
    return null;
  }
  const percent = Math.round(progress.progression * 100);
  return (
    <div className={styles.progressBlock}>
      <progress className={styles.progressBar} max={100} value={percent} aria-hidden="true" />
      <span>
        {progress.finished
          ? t('library.progress.finished')
          : t('library.book.progress', { percent, date: formatDate(progress.modified) })}
      </span>
    </div>
  );
}

function Kicker({ card }: { card: WebPublicationDetail['card'] }): ReactNode {
  const { t } = useTranslation();
  if (card.series === null) {
    return null;
  }
  return (
    <Link to={`/series/${String(card.series.id)}`} className={styles.kicker}>
      {card.seriesPosition === null
        ? card.series.name
        : t('library.book.seriesKicker', { name: card.series.name, position: card.seriesPosition })}
    </Link>
  );
}

function Byline({ card }: { card: WebPublicationDetail['card'] }): ReactNode {
  const { t } = useTranslation();
  if (card.authors.length === 0) {
    return null;
  }
  return (
    <p className={styles.byline}>
      {t('library.book.byline')}{' '}
      {card.authors.map((author, index) => (
        <span key={author.id}>
          {index > 0 ? ', ' : null}
          <Link to={`/authors/${String(author.id)}`}>{author.name}</Link>
        </span>
      ))}
    </p>
  );
}

function Metaline({ card }: { card: WebPublicationDetail['card'] }): ReactNode {
  const formats = formatLabels(card.formats);
  const parts = [
    card.rating ? <Rating key="rating" rating={card.rating} /> : null,
    formats === '' ? null : <span key="formats">{formats}</span>,
  ].filter((part) => part !== null);
  if (parts.length === 0) {
    return null;
  }
  return (
    <div className={styles.metaline}>
      {parts.map((part, index) => (
        <Fragment key={part.key ?? index}>
          {index > 0 ? <span className={styles.dot} aria-hidden="true" /> : null}
          {part}
        </Fragment>
      ))}
    </div>
  );
}

function Hero({ detail, admin }: { detail: WebPublicationDetail; admin: boolean }): ReactNode {
  const { t } = useTranslation();
  const card = detail.card;
  return (
    <section className={styles.hero} aria-labelledby="book-title">
      <div className={styles.jacket}>
        <Cover card={card} eager />
      </div>
      <div className={styles.heroBody}>
        <Kicker card={card} />
        <h1 id="book-title" className={styles.title}>
          {card.title}
        </h1>
        {detail.subtitle === null ? null : <p className={styles.subtitle}>{detail.subtitle}</p>}
        <Byline card={card} />
        <Metaline card={card} />
        <div className={styles.dock}>
          <BookActions detail={detail} admin={admin} />
        </div>
        <Progress detail={detail} />
        {card.unavailable ? (
          <p className={cx(ui.notice, styles.notice)}>{t('library.book.unavailable')}</p>
        ) : null}
      </div>
    </section>
  );
}

function Collections({
  detail,
  admin,
}: {
  detail: WebPublicationDetail;
  admin: boolean;
}): ReactNode {
  const { t } = useTranslation();
  if (!admin && detail.collections.length === 0) {
    return null;
  }
  return (
    <section aria-labelledby="book-collections">
      <h2 id="book-collections">{t('library.book.collections')}</h2>
      {admin ? (
        <AddToCollection
          publicationId={detail.card.id}
          collectionHref={(id) => `/library/collections/${String(id)}`}
        />
      ) : (
        <ul className={styles.links}>
          {detail.collections.map((collection) => (
            <li key={collection.id}>
              <Link to={`/collections/${String(collection.id)}`}>{collection.name}</Link>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function hasAbout(detail: WebPublicationDetail): boolean {
  return plainText(detail.description).length > 0 || detail.tags.length > 0;
}

function About({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <section className={styles.about} aria-labelledby="book-about">
      <h2 id="book-about">{t('library.book.about')}</h2>
      <BookDescription html={detail.description} />
      <BookTags detail={detail} />
    </section>
  );
}

function Files({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  if (detail.files.length === 0) {
    return null;
  }
  return (
    <section aria-labelledby="book-files">
      <h2 id="book-files">{t('library.book.files')}</h2>
      <BookFiles detail={detail} />
    </section>
  );
}

function BookBody({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const admin = isAdmin(useSession().data);
  const series = detail.card.series;
  // Without a description the files take the wide column, so a long track list has room.
  const about = hasAbout(detail);
  return (
    <>
      <Backdrop area="book" src={detail.card.cover} preview={detail.preview} />
      <div className={styles.book}>
        <Hero detail={detail} admin={admin} />
        <BookColophon detail={detail} />
        <div className={styles.body}>
          {about ? (
            <About detail={detail} />
          ) : (
            <div className={styles.aside}>
              <Files detail={detail} />
            </div>
          )}
          <aside className={styles.aside} aria-label={t('library.book.aside')}>
            <section aria-labelledby="book-credits">
              <h2 id="book-credits">{t('library.book.credits')}</h2>
              <BookCredits detail={detail} />
            </section>
            {about ? <Files detail={detail} /> : null}
            <Collections detail={detail} admin={admin} />
          </aside>
        </div>
        {series !== null && detail.seriesItems.length > 1 ? (
          <SeriesShelf series={series} cards={detail.seriesItems} current={detail.card.id} />
        ) : null}
      </div>
    </>
  );
}

export function BookPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const query = usePublication(id);
  return (
    <LibraryPage title={query.data?.card.title ?? t('library.book.loading')} hideHeading>
      <QueryState query={query} lines={8}>
        {(detail) => <BookBody detail={detail} />}
      </QueryState>
    </LibraryPage>
  );
}
