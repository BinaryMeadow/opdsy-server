import type { ReactNode } from 'react';
import { Suspense } from 'react';
import { lazyNamed } from '../../components/lazyNamed';
import { useTranslation } from 'react-i18next';
import { useParams, useSearchParams } from 'react-router';
import { EmptyState } from '../../components/EmptyState';
import { ErrorMessage, Loading } from '../../components/Feedback';
import {
  publicationPath,
  useAudiobook,
  useEpub,
  usePages,
  useProgression,
  usePublication,
} from '../api';
import { authorNames } from '../Cards';
import type { ProgressionDocument } from '../progression';
import type { WebPublicationDetail, WebReaders } from '../types';
import styles from './reader.module.css';
import { ReaderShell } from './ReaderShell';

const AudioReader = lazyNamed(async () => (await import('./AudioReader')).AudioReader);
const ComicReader = lazyNamed(async () => (await import('./ComicReader')).ComicReader);
const EpubReader = lazyNamed(async () => (await import('./EpubReader')).EpubReader);
const PdfReader = lazyNamed(async () => (await import('./PdfReader')).PdfReader);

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

function ReaderLoading({
  id,
  title,
  query,
}: {
  id: number;
  title: string;
  query: { isError: boolean; error: unknown };
}): ReactNode {
  return (
    <ReaderShell publicationId={id} title={title} progress={null}>
      <div className={styles.loading}>
        {query.isError ? <ErrorMessage error={query.error} /> : <Loading lines={4} />}
      </div>
    </ReaderShell>
  );
}

function PdfPages({ detail, initial }: Omit<ReaderProps, 'kind'>): ReactNode {
  const id = detail.card.id;
  const title = detail.card.title;
  const pages = usePages(id, true);
  const pdf = detail.files.find((file) => file.mediaType === 'application/pdf');
  if (pages.data !== undefined) {
    return (
      <ComicReader
        publicationId={id}
        identifier={detail.identifier}
        title={title}
        manifest={pages.data}
        initial={initial}
        {...(pdf === undefined
          ? {}
          : { original: publicationPath(id, `/files/${String(pdf.id)}/inline`) })}
      />
    );
  }
  if (!pages.isError) {
    return <ReaderLoading id={id} title={title} query={pages} />;
  }
  return (
    <PdfReader
      publicationId={id}
      identifier={detail.identifier}
      fileId={pdf?.id ?? 0}
      title={title}
      pageCount={detail.numberOfPages}
      initial={initial}
    />
  );
}

function Reader({ detail, kind, initial }: ReaderProps): ReactNode {
  const id = detail.card.id;
  const title = detail.card.title;
  const pages = usePages(id, kind === 'pages');
  const audio = useAudiobook(id, kind === 'audio');
  const epub = useEpub(id, kind === 'epub');
  if (kind === 'pdf') {
    return <PdfPages detail={detail} initial={initial} />;
  }
  const query = { pages, audio, epub }[kind];
  if (query.data === undefined) {
    return <ReaderLoading id={id} title={title} query={query} />;
  }
  if (kind === 'pages' && pages.data !== undefined) {
    return (
      <ComicReader
        publicationId={id}
        identifier={detail.identifier}
        title={title}
        manifest={pages.data}
        initial={initial}
      />
    );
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
  if (epub.data !== undefined) {
    return (
      <EpubReader
        publicationId={id}
        title={title}
        identifier={detail.identifier}
        book={epub.data}
        initial={initial}
      />
    );
  }
  return null;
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
  return (
    <Suspense
      fallback={
        <ReaderLoading
          id={id}
          title={detail.data.card.title}
          query={{ isError: false, error: null }}
        />
      }
    >
      <Reader detail={detail.data} kind={kind} initial={progression.data ?? null} />
    </Suspense>
  );
}
