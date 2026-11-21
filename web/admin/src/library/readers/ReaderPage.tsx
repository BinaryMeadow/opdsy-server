import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams, useSearchParams } from 'react-router';
import { EmptyState } from '../../components/EmptyState';
import { ErrorMessage, Loading } from '../../components/Feedback';
import { useAudiobook, useEpub, usePages, useProgression, usePublication } from '../api';
import { authorNames } from '../Cards';
import type { ProgressionDocument } from '../progression';
import type { WebPublicationDetail, WebReaders } from '../types';
import { AudioReader } from './AudioReader';
import { ComicReader } from './ComicReader';
import { EpubReader } from './EpubReader';
import { PdfReader } from './PdfReader';
import styles from './reader.module.css';
import { ReaderShell } from './ReaderShell';

type Kind = keyof WebReaders;
const ORDER: Kind[] = ['epub', 'pages', 'audio', 'pdf'];

function chooseKind(readers: WebReaders | undefined, requested: string | null): Kind | null {
  if (readers === undefined) {
    return null;
  }
  const wanted = ORDER.find((kind) => kind === requested && readers[kind]);
  return wanted ?? ORDER.find((kind) => readers[kind]) ?? null;
}

interface ReaderProps {
  detail: WebPublicationDetail;
  kind: Kind;
  initial: ProgressionDocument | null;
}

function Reader({ detail, kind, initial }: ReaderProps): ReactNode {
  const id = detail.card.id;
  const title = detail.card.title;
  const pages = usePages(id, kind === 'pages');
  const audio = useAudiobook(id, kind === 'audio');
  const epub = useEpub(id, kind === 'epub');
  const query = { pages, audio, epub, pdf: null }[kind];
  if (query !== null && query.data === undefined) {
    return (
      <ReaderShell publicationId={id} title={title} progress={null}>
        <div className={styles.loading}>
          {query.isError ? <ErrorMessage error={query.error} /> : <Loading lines={4} />}
        </div>
      </ReaderShell>
    );
  }
  if (kind === 'pages' && pages.data !== undefined) {
    return <ComicReader publicationId={id} title={title} manifest={pages.data} initial={initial} />;
  }
  if (kind === 'audio' && audio.data !== undefined) {
    return (
      <AudioReader
        publicationId={id}
        title={title}
        author={authorNames(detail.card)}
        cover={detail.card.cover}
        book={audio.data}
        initial={initial}
      />
    );
  }
  if (kind === 'epub' && epub.data !== undefined) {
    return <EpubReader publicationId={id} title={title} book={epub.data} initial={initial} />;
  }
  const pdf = detail.files.find((file) => file.mediaType === 'application/pdf');
  return (
    <PdfReader
      publicationId={id}
      fileId={pdf?.id ?? 0}
      title={title}
      pageCount={detail.numberOfPages}
      initial={initial}
    />
  );
}

export function ReaderPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const [params] = useSearchParams();
  const detail = usePublication(id);
  const progression = useProgression(id);
  const kind = chooseKind(detail.data?.readers, params.get('as'));
  const error = detail.error ?? progression.error;
  if (detail.data === undefined || progression.isPending) {
    return (
      <ReaderShell
        publicationId={id}
        title={detail.data?.card.title ?? t('library.book.loading')}
        progress={null}
      >
        <div className={styles.loading}>
          {error === null ? <Loading lines={4} /> : <ErrorMessage error={error} />}
        </div>
      </ReaderShell>
    );
  }
  if (kind === null) {
    return (
      <ReaderShell publicationId={id} title={detail.data.card.title} progress={null}>
        <EmptyState
          icon="book"
          title={t('library.reader.unsupportedTitle')}
          message={t('library.reader.unsupportedMessage')}
        />
      </ReaderShell>
    );
  }
  return <Reader detail={detail.data} kind={kind} initial={progression.data ?? null} />;
}
