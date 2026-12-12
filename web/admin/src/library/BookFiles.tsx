import type { ReactNode } from 'react';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { formatBytes, formatDuration } from '../components/format';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { DownloadAll, fileHref, fileName, joined, Path, summary, Track } from './BookFileParts';
import styles from './bookFiles.module.css';
import { FilesDrawer } from './FilesDrawer';
import { formatLabel } from './formats';
import type { WebPublicationDetail } from './types';

const INLINE_FILES = 4;
const PREVIEW_FILES = 3;

function InlineFiles({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <ul className={styles.files}>
      {detail.files.map((file) => (
        <li key={file.id}>
          <span className={styles.format}>{formatLabel(file.mediaType)}</span>
          <span className={styles.name}>{fileName(file)}</span>
          <a
            className={styles.icon}
            href={fileHref(detail, file)}
            download
            aria-label={t('library.book.downloadFile', { name: file.fileName })}
          >
            <Icon name="download" size={18} />
          </a>
          <span className={styles.sub}>
            {joined([
              formatBytes(file.length),
              file.duration === null ? null : formatDuration(file.duration),
            ])}
          </span>
          <Path path={file.relativePath} />
        </li>
      ))}
    </ul>
  );
}

function FilesSummary({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const files = detail.files;
  const audio = detail.card.kind === 'audiobook';
  return (
    <div className={styles.card}>
      <div className={styles.cardTop}>
        <span className={styles.cardIcon} aria-hidden="true">
          <Icon name={audio ? 'headphones' : 'list'} size={20} />
        </span>
        <div>
          <b>
            {t(audio ? 'library.book.audiobookFiles' : 'library.book.fileCount', {
              count: files.length,
            })}
          </b>
          <small>{summary(files)}</small>
        </div>
      </div>
      {detail.audiobookPackage ? <DownloadAll detail={detail} /> : null}
      <ol
        className={styles.tracks}
        aria-label={t('library.book.firstFiles', { shown: PREVIEW_FILES, count: files.length })}
      >
        {files.slice(0, PREVIEW_FILES).map((file, index) => (
          <Track key={file.id} detail={detail} file={file} position={index + 1} size={false} />
        ))}
      </ol>
      <button
        ref={opener}
        type="button"
        className={styles.showAll}
        aria-haspopup="dialog"
        onClick={() => {
          setOpen(true);
        }}
      >
        {t('library.book.showAllFiles', { count: files.length })}
        <Icon name="chevron" size={16} className={ui.flip} />
      </button>
      <FilesDrawer
        detail={detail}
        open={open}
        opener={opener}
        onClose={() => {
          setOpen(false);
        }}
      />
    </div>
  );
}

export function BookFiles({ detail }: { detail: WebPublicationDetail }): ReactNode {
  if (detail.files.length > INLINE_FILES) {
    return <FilesSummary detail={detail} />;
  }
  return (
    <div className={styles.inline}>
      <InlineFiles detail={detail} />
      {detail.audiobookPackage ? <DownloadAll detail={detail} /> : null}
    </div>
  );
}
