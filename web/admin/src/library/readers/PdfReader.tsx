import type { ReactNode } from 'react';
import { useEffect, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../../components/Icon';
import { publicationPath } from '../api';
import type { ProgressionDocument } from '../progression';
import { pdfPage, pdfPosition } from '../progression';
import styles from './reader.module.css';
import { ReaderButton, ReaderShell } from './ReaderShell';
import { useProgressionSaver } from './useProgressionSaver';

interface PdfReaderProps {
  publicationId: number;
  fileId: number;
  title: string;
  pageCount: number | null;
  initial: ProgressionDocument | null;
}

export function PdfReader({
  publicationId,
  fileId,
  title,
  pageCount,
  initial,
}: PdfReaderProps): ReactNode {
  const { t } = useTranslation();
  const [page, setPage] = useState(() => pdfPage(initial, pageCount));
  const [draft, setDraft] = useState(String(page));
  const inputId = useId();
  const save = useProgressionSaver(publicationId);
  const inline = publicationPath(publicationId, `/files/${String(fileId)}/inline`);
  const source = `${inline}#page=${String(page)}`;

  useEffect(() => {
    save(pdfPosition(page, pageCount));
  }, [save, page, pageCount]);

  const go = (next: number): void => {
    const bounded = Math.max(1, pageCount === null ? next : Math.min(next, pageCount));
    setPage(bounded);
    setDraft(String(bounded));
  };

  const controls = (
    <form
      className={styles.pageForm}
      onSubmit={(event) => {
        event.preventDefault();
        const value = Number.parseInt(draft, 10);
        if (Number.isFinite(value)) {
          go(value);
        }
      }}
    >
      <label htmlFor={inputId} className={styles.pageLabel}>
        {t('library.reader.page')}
      </label>
      <input
        id={inputId}
        className={styles.pageInput}
        inputMode="numeric"
        value={draft}
        onChange={(event) => {
          setDraft(event.target.value.replace(/\D/g, '').slice(0, 6));
        }}
      />
      {pageCount === null ? null : (
        <span className={styles.pageLabel}>
          {t('library.reader.ofCount', { count: pageCount })}
        </span>
      )}
      <ReaderButton
        icon="check"
        label={t('library.reader.markFinished')}
        disabled={pageCount === null}
        onClick={() => {
          if (pageCount !== null) {
            go(pageCount);
          }
        }}
      />
      <a
        className={styles.tool}
        href={inline}
        aria-label={t('library.reader.openPdf')}
        title={t('library.reader.openPdf')}
      >
        <Icon name="open" size={20} />
      </a>
    </form>
  );

  return (
    <ReaderShell
      publicationId={publicationId}
      title={title}
      progress={pageCount === null ? null : pdfPosition(page, pageCount).progression}
      controls={controls}
    >
      <p className={styles.pdfHint}>{t('library.reader.pdfHint')}</p>
      <iframe
        key={page}
        className={styles.pdf}
        src={source}
        title={t('library.reader.pdfTitle', { title })}
      />
    </ReaderShell>
  );
}
