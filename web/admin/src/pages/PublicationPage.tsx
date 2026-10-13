import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ApiError } from '../api/client';
import { usePublication } from '../api/publications';
import type { PublicationDetail } from '../api/types';
import { QueryState } from '../components/Feedback';
import { formatBytes, formatDateTime } from '../components/format';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { CoverPanel } from './CoverPanel';
import { NotFoundPage } from './ErrorPage';
import { HistoryPanel } from './HistoryPanel';
import { MetadataForm } from './MetadataForm';

function Files({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <ul className={styles.list}>
      {publication.files.map((file) => (
        <li key={file.id} className={styles.row}>
          <code className={styles.code}>{file.relativePath}</code>
          <span className={styles.caption}>{file.mediaType}</span>
          <span className={styles.caption}>{formatBytes(file.length)}</span>
          {file.isMissing ? (
            <span className={styles.badgeDanger}>{t('files.states.missing')}</span>
          ) : null}
          {file.scanError === null ? null : (
            <span className={styles.badgeWarning}>{file.scanError}</span>
          )}
        </li>
      ))}
    </ul>
  );
}

function Detail({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <Page
      title={publication.title}
      description={t('publication.added', { date: formatDateTime(publication.added) })}
    >
      {publication.unavailableSince === null ? null : (
        <p className={styles.notice}>
          {t('publication.unavailable', { date: formatDateTime(publication.unavailableSince) })}
        </p>
      )}
      <Card title={t('metadata.title')}>
        <MetadataForm publication={publication} />
      </Card>
      <Card title={t('history.title')}>
        <HistoryPanel publicationId={publication.id} />
      </Card>
      <Card title={t('cover.title')}>
        <CoverPanel publication={publication} />
      </Card>
      <Card title={t('publication.files')}>
        <Files publication={publication} />
      </Card>
    </Page>
  );
}

export function PublicationPage(): ReactNode {
  const params = useParams();
  const id = Number(params.id);
  const publication = usePublication(Number.isInteger(id) ? id : 0);
  if (publication.error instanceof ApiError && publication.error.status === 404) {
    return <NotFoundPage />;
  }
  return <QueryState query={publication}>{(data) => <Detail publication={data} />}</QueryState>;
}
