import type { ReactNode } from 'react';
import { Fragment } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatBytes, formatDuration } from '../components/format';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { publicationPath } from './api';
import styles from './bookFiles.module.css';
import { formatLabel } from './formats';
import type { WebPublicationDetail } from './types';

export type WebFile = WebPublicationDetail['files'][number];

export function fileName(file: WebFile): string {
  return file.trackTitle ?? file.fileName;
}

export function fileHref(detail: WebPublicationDetail, file: WebFile): string {
  return publicationPath(detail.card.id, `/files/${String(file.id)}`);
}

export function joined(parts: (string | null)[]): string {
  return parts.filter((part) => part !== null && part !== '').join(' · ');
}

export function folderOf(files: readonly WebFile[]): string {
  const folders = files.map((file) => file.relativePath.split('/').slice(0, -1));
  const [first = []] = folders;
  let length = first.length;
  for (const folder of folders) {
    let index = 0;
    while (index < length && folder[index] === first[index]) {
      index += 1;
    }
    length = index;
  }
  return length === 0 ? '' : `${first.slice(0, length).join('/')}/`;
}

export function summary(files: readonly WebFile[]): string {
  const formats = [...new Set(files.map((file) => formatLabel(file.mediaType)))].join(', ');
  const seconds = files.reduce((total, file) => total + (file.duration ?? 0), 0);
  return joined([
    formats,
    formatBytes(files.reduce((total, file) => total + file.length, 0)),
    seconds > 0 ? formatDuration(seconds) : null,
  ]);
}

export function Path({ path, className }: { path: string; className?: string }): ReactNode {
  return (
    <span className={className ?? styles.path} dir="ltr" translate="no">
      {path.split('/').map((segment, index, segments) => (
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
  );
}

export function DownloadAll({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <a
      className={cx(ui.button, styles.downloadAll)}
      href={publicationPath(detail.card.id, '/audiobook/package')}
      download
      aria-label={t('library.book.downloadAllLabel', { count: detail.files.length })}
    >
      <Icon name="download" size={18} />
      <span>{t('library.book.downloadAll')}</span>
    </a>
  );
}

export function Track({
  detail,
  file,
  position,
  size,
}: {
  detail: WebPublicationDetail;
  file: WebFile;
  position: number;
  size: boolean;
}): ReactNode {
  const { t } = useTranslation();
  const name = fileName(file);
  return (
    <li className={styles.track}>
      <span className={styles.number} aria-hidden="true">
        {position}
      </span>
      <span className={styles.trackName} title={file.relativePath}>
        {name}
      </span>
      {size ? <span className={styles.size}>{formatBytes(file.length)}</span> : null}
      <span className={styles.duration}>
        {file.duration === null ? formatLabel(file.mediaType) : formatDuration(file.duration)}
      </span>
      <a
        className={styles.icon}
        href={fileHref(detail, file)}
        download
        aria-label={t('library.book.downloadTrack', { position, name })}
      >
        <Icon name="download" size={18} />
      </a>
    </li>
  );
}
