import type { ReactNode, RefObject } from 'react';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../components/Icon';
import { useModal } from '../hooks/useModal';
import ui from '../styles/ui.module.css';
import type { WebFile } from './BookFileParts';
import { DownloadAll, fileName, folderOf, joined, Path, summary, Track } from './BookFileParts';
import styles from './bookFiles.module.css';
import type { WebPublicationDetail } from './types';

function matches(file: WebFile, position: number, query: string): boolean {
  return (
    query === '' ||
    String(position) === query ||
    fileName(file).toLowerCase().includes(query) ||
    file.fileName.toLowerCase().includes(query)
  );
}

function useBackdropClose(ref: RefObject<HTMLDialogElement | null>): void {
  useEffect(() => {
    const dialog = ref.current;
    const backdrop = (event: MouseEvent): void => {
      if (event.target === dialog) {
        dialog?.close();
      }
    };
    dialog?.addEventListener('click', backdrop);
    return () => {
      dialog?.removeEventListener('click', backdrop);
    };
  }, [ref]);
}

function DrawerHead({
  detail,
  id,
  onClose,
}: {
  detail: WebPublicationDetail;
  id: string;
  onClose: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const files = detail.files;
  const folder = folderOf(files);
  return (
    <div className={styles.head}>
      <div>
        <h2 id={`${id}-title`}>{t('library.book.files')}</h2>
        <p id={`${id}-summary`} className={styles.headSummary}>
          {joined([t('library.book.fileCount', { count: files.length }), summary(files)])}
        </p>
        {folder === '' ? null : <Path path={folder} />}
      </div>
      <button
        type="button"
        className={styles.close}
        aria-label={t('library.book.closeFiles')}
        onClick={onClose}
      >
        <Icon name="close" size={20} />
      </button>
    </div>
  );
}

function FileList({
  detail,
  input,
}: {
  detail: WebPublicationDetail;
  input: RefObject<HTMLInputElement | null>;
}): ReactNode {
  const { t } = useTranslation();
  const [filter, setFilter] = useState('');
  const files = detail.files;
  const query = filter.trim().toLowerCase();
  const hits = files
    .map((file, index) => ({ file, position: index + 1 }))
    .filter(({ file, position }) => matches(file, position, query));

  return (
    <>
      <div className={styles.tools}>
        <label className={styles.filter}>
          <Icon name="search" size={18} />
          <span className={ui.visuallyHidden}>{t('library.book.filterFiles')}</span>
          <input
            ref={input}
            type="search"
            value={filter}
            placeholder={t('library.book.filterPlaceholder')}
            autoComplete="off"
            onChange={(event) => {
              setFilter(event.target.value);
            }}
          />
        </label>
        <p className={styles.count} aria-live="polite">
          {query === ''
            ? t('library.book.fileCount', { count: files.length })
            : t('library.book.filteredFiles', { shown: hits.length, count: files.length })}
        </p>
      </div>
      <ol className={styles.list} aria-label={t('library.book.allFiles')}>
        {hits.map(({ file, position }) => (
          <Track key={file.id} detail={detail} file={file} position={position} size />
        ))}
        {hits.length === 0 ? (
          <li className={styles.empty}>{t('library.book.noFilesMatch')}</li>
        ) : null}
      </ol>
    </>
  );
}

export function FilesDrawer({
  detail,
  open,
  onClose,
  opener,
}: {
  detail: WebPublicationDetail;
  open: boolean;
  onClose: () => void;
  opener: RefObject<HTMLButtonElement | null>;
}): ReactNode {
  const ref = useModal(open);
  const id = useId();
  const input = useRef<HTMLInputElement>(null);
  useBackdropClose(ref);

  useEffect(() => {
    // Runs after useModal has opened the dialog. Only jump to the filter where it will not open
    // an on-screen keyboard over the sheet.
    if (open && window.matchMedia('(pointer: fine)').matches) {
      input.current?.focus();
    }
  }, [open]);

  return (
    <dialog
      ref={ref}
      className={styles.drawer}
      aria-labelledby={`${id}-title`}
      aria-describedby={`${id}-summary`}
      onClose={() => {
        onClose();
        opener.current?.focus();
      }}
    >
      {open ? (
        <div className={styles.sheet}>
          <DrawerHead
            detail={detail}
            id={id}
            onClose={() => {
              ref.current?.close();
            }}
          />
          <FileList detail={detail} input={input} />
          {detail.audiobookPackage ? (
            <div className={styles.foot}>
              <DownloadAll detail={detail} />
            </div>
          ) : null}
        </div>
      ) : null}
    </dialog>
  );
}
