import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { formatBytes } from '../components/format';
import styles from '../styles/ui.module.css';
import local from './UploadsPage.module.css';
import type { QueueItem } from './uploadQueue';
import { summarise } from './uploadQueue';

const BADGES: Record<string, string | undefined> = {
  Imported: styles.badgeSuccess,
  Pending: styles.badgeAccent,
  Rejected: styles.badgeDanger,
  failed: styles.badgeDanger,
};

function stateKey(item: QueueItem): string {
  return item.result?.state ?? item.state;
}

function Row({ item }: { item: QueueItem }): ReactNode {
  const { t } = useTranslation();
  const key = stateKey(item);
  const detail = item.result?.error ?? item.error ?? item.result?.target ?? item.result?.storedAs;
  return (
    <li className={local.file}>
      <span className={local.fileText}>
        <span className={local.fileName}>{item.file.name}</span>
        <span className={styles.caption}>
          {formatBytes(item.file.size)}
          {detail === null || detail === undefined ? null : ` · ${detail}`}
        </span>
      </span>
      {item.state === 'uploading' ? (
        <progress
          className={local.progress}
          max={1}
          value={item.progress}
          aria-label={t('uploads.progress', { name: item.file.name })}
        />
      ) : null}
      <span className={BADGES[key] ?? styles.badge}>{t(`uploads.states.${key}`)}</span>
    </li>
  );
}

export function UploadList({ items }: { items: readonly QueueItem[] }): ReactNode {
  const { t } = useTranslation();
  const counts = summarise(items);
  return (
    <>
      <p className={styles.muted} aria-live="polite">
        {t('uploads.summary', {
          imported: counts.Imported ?? 0,
          pending: counts.Pending ?? 0,
          rejected: (counts.Rejected ?? 0) + (counts.failed ?? 0),
        })}
      </p>
      <ul className={local.files}>
        {items.map((item) => (
          <Row key={item.id} item={item} />
        ))}
      </ul>
    </>
  );
}
