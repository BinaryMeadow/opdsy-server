import { Fragment, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { isAdmin, useSession } from '../../api/session';
import { ErrorMessage, QueryState } from '../../components/Feedback';
import { formatBytes, formatDate, formatDuration } from '../../components/format';
import { BookDescription } from '../BookDescription';
import { Icon } from '../../components/Icon';
import ui from '../../styles/ui.module.css';
import { AddToCollection } from '../AddToCollection';
import { Backdrop } from '../Backdrop';
import { FixMatch } from '../FixMatch';
import { DeleteBook } from '../DeleteBook';
import { publicationPath, useMarkProgress, usePublication } from '../api';
import { FavouriteButton } from '../FavouriteButton';
import styles from '../book.module.css';
import { Cover, Shelf } from '../Cards';
import { formatLabel } from '../formats';
import { deviceId, toDocument } from '../progression';
import { LibraryPage } from '../LibraryPage';
import type { WebPublicationDetail, WebReaders } from '../types';
import { Rating } from '../Rating';
import { BookFacts, BookTags } from './BookFacts';

type ReaderKind = keyof WebReaders;

const READER_ORDER: ReaderKind[] = ['epub', 'pages', 'audio', 'pdf'];

function ReadButtons({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const kinds = READER_ORDER.filter((kind) => detail.readers[kind]);
  const labels: Record<ReaderKind, string> = {
    epub: t('library.book.read'),
    pages: t('library.book.readComic'),
    audio: t('library.book.listen'),
    pdf: t('library.book.readPdf'),
  };
  const progress = detail.card.progress;
  const resume = progress !== null && !progress.finished && progress.progression > 0;
  return (
    <>
      {kinds.map((kind, index) => (
        <Link
          key={kind}
          to={`/books/${String(detail.card.id)}/read?as=${kind}`}
          className={index === 0 ? ui.primary : ui.button}
        >
          <Icon name={kind === 'audio' ? 'play' : 'book'} size={18} />
          {index === 0 && resume ? t('library.book.resume') : labels[kind]}
        </Link>
      ))}
    </>
  );
}

function MarkProgress({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const mark = useMarkProgress(detail.card.id);
  const progress = detail.card.progress;
  return (
    <>
      {progress?.finished === true ? null : (
        <button
          type="button"
          className={ui.button}
          disabled={mark.isPending}
          onClick={() => {
            mark.mutate(
              toDocument(
                { progression: 1 },
                { id: deviceId(), name: t('library.reader.deviceName') },
              ),
            );
          }}
        >
          <Icon name="check" size={18} />
          {t('library.book.markRead')}
        </button>
      )}
      {progress === null ? null : (
        <button
          type="button"
          className={ui.button}
          disabled={mark.isPending}
          onClick={() => {
            mark.mutate(null);
          }}
        >
          <Icon name="retry" size={18} />
          {t('library.book.markUnread')}
        </button>
      )}
      {mark.isError ? <ErrorMessage error={mark.error} /> : null}
    </>
  );
}

function Files({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <ul className={styles.files}>
      {detail.files.map((file) => (
        <li key={file.id}>
          <span className={styles.fileFormat}>{formatLabel(file.mediaType)}</span>
          <span className={styles.fileName}>
            {file.trackTitle ?? file.fileName}
            <span className={ui.muted}>
              {[
                formatBytes(file.length),
                file.duration === null ? null : formatDuration(file.duration),
              ]
                .filter((part) => part !== null)
                .join(' · ')}
            </span>
            <span className={styles.filePath} dir="ltr" translate="no">
              {file.relativePath.split('/').map((segment, index, segments) => (
                <Fragment key={index}>
                  {segment}
                  {index < segments.length - 1 ? (
                    <>
                      /<wbr />
                    </>
                  ) : null}
                </Fragment>
              ))}
            </span>
          </span>
          <a
            className={ui.button}
            href={publicationPath(detail.card.id, `/files/${String(file.id)}`)}
            download
            aria-label={t('library.book.downloadFile', { name: file.fileName })}
          >
            <Icon name="download" size={16} />
            <span className={styles.downloadText}>{t('library.book.download')}</span>
          </a>
        </li>
      ))}
    </ul>
  );
}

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
      <span className={ui.muted}>
        {progress.finished
          ? t('library.progress.finished')
          : t('library.book.progress', { percent, date: formatDate(progress.modified) })}
      </span>
    </div>
  );
}

function Hero({ detail, admin }: { detail: WebPublicationDetail; admin: boolean }): ReactNode {
  const { t } = useTranslation();
  const card = detail.card;
  return (
    <section className={styles.hero}>
      <div className={styles.heroCover}>
        <Cover card={card} eager />
      </div>
      <div className={styles.heroBody}>
        <h1 className={styles.title}>{card.title}</h1>
        {detail.subtitle === null ? null : <p className={styles.subtitle}>{detail.subtitle}</p>}
        {card.authors.length > 0 ? (
          <p className={styles.byline}>
            {card.authors.map((author, index) => (
              <span key={author.id}>
                {index > 0 ? ', ' : null}
                <Link to={`/authors/${String(author.id)}`}>{author.name}</Link>
              </span>
            ))}
          </p>
        ) : null}
        {card.series === null ? null : (
          <p>
            <Link to={`/series/${String(card.series.id)}`} className={styles.seriesLink}>
              {card.seriesPosition === null
                ? card.series.name
                : t('library.seriesPosition', {
                    name: card.series.name,
                    position: card.seriesPosition,
                  })}
            </Link>
          </p>
        )}
        {card.rating ? (
          <p>
            <Rating rating={card.rating} />
          </p>
        ) : null}
        <Progress detail={detail} />
        {card.unavailable ? <p className={ui.notice}>{t('library.book.unavailable')}</p> : null}
        <div className={styles.actions}>
          <ReadButtons detail={detail} />
          <MarkProgress detail={detail} />
          <FavouriteButton detail={detail} />
          {admin ? (
            <>
              <a className={ui.button} href={`/admin/publications/${String(card.id)}`}>
                <Icon name="edit" size={18} />
                {t('library.book.edit')}
              </a>
              <FixMatch
                publicationId={card.id}
                title={card.title}
                author={card.authors[0]?.name ?? null}
              />
              <DeleteBook publicationId={card.id} title={card.title} />
            </>
          ) : null}
        </div>
        <BookDescription html={detail.description} />
        <BookTags detail={detail} />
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
    <section className={styles.panel} aria-labelledby="book-collections">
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

function BookBody({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const admin = isAdmin(useSession().data);
  const series = detail.card.series;
  return (
    <>
      <Backdrop area="book" src={detail.card.cover} preview={detail.preview} />
      <Hero detail={detail} admin={admin} />
      <div className={styles.columns}>
        <div className={styles.stack}>
          <section className={styles.panel} aria-labelledby="book-details">
            <h2 id="book-details">{t('library.book.details')}</h2>
            <BookFacts detail={detail} />
          </section>
          <Collections detail={detail} admin={admin} />
        </div>
        <section className={styles.panel} aria-labelledby="book-files">
          <h2 id="book-files">{t('library.book.files')}</h2>
          <Files detail={detail} />
        </section>
      </div>
      {series !== null && detail.seriesItems.length > 1 ? (
        <Shelf
          title={t('library.book.moreInSeries', { name: series.name })}
          to={`/series/${String(series.id)}`}
          total={detail.seriesItems.length}
          cards={detail.seriesItems}
        />
      ) : null}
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
