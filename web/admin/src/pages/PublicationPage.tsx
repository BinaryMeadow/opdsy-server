import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { ApiError } from '../api/client';
import { useDeletePublication, usePublication } from '../api/publications';
import type { PublicationDetail } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { Icon } from '../components/Icon';
import { formatBytes, formatDateTime } from '../components/format';
import { Card, Page } from '../components/Page';
import { AddToCollection } from '../library/AddToCollection';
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

function DeletePanel({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const remove = useDeletePublication();
  const [confirming, setConfirming] = useState(false);
  return (
    <Card title={t('publication.dangerZone')} icon="trash">
      <p className={styles.muted}>
        {publication.canDelete ? t('publication.deleteMessage') : t('publication.cannotDelete')}
      </p>
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <div className={styles.row}>
        <button
          type="button"
          className={styles.danger}
          disabled={!publication.canDelete || remove.isPending}
          onClick={() => {
            setConfirming(true);
          }}
        >
          <Icon name="trash" size={18} />
          {t('publication.delete')}
        </button>
      </div>
      <ConfirmDialog
        open={confirming}
        title={t('publication.deleteTitle', { title: publication.title })}
        message={t('publication.deleteMessage')}
        confirmLabel={t('publication.delete')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          setConfirming(false);
          remove.mutate(publication.id, {
            onSuccess: () => {
              void navigate('/publications', { state: { deleted: true } });
            },
          });
        }}
      />
    </Card>
  );
}

function Detail({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  return (
    <Page
      title={publication.title}
      icon="book"
      description={t('publication.added', { date: formatDateTime(publication.added) })}
    >
      {publication.unavailableSince === null ? null : (
        <p className={styles.notice}>
          {t('publication.unavailable', { date: formatDateTime(publication.unavailableSince) })}
        </p>
      )}
      <Card title={t('metadata.title')} icon="edit">
        {publication.match ? (
          <p className={styles.muted}>
            {publication.match.matchedAt === null
              ? t('publication.matchedTo', { provider: publication.match.providerName })
              : t('publication.matchedToOn', {
                  provider: publication.match.providerName,
                  date: formatDateTime(publication.match.matchedAt),
                })}
          </p>
        ) : null}
        <MetadataForm publication={publication} />
      </Card>
      <Card title={t('history.title')} icon="timer">
        <HistoryPanel publicationId={publication.id} />
      </Card>
      <Card title={t('cover.title')} icon="image">
        <CoverPanel publication={publication} />
      </Card>
      <Card title={t('publication.files')} icon="folder">
        <Files publication={publication} />
      </Card>
      <Card title={t('library.picker.yourCollections')} icon="collection">
        <AddToCollection
          publicationId={publication.id}
          collectionHref={(id) => `/library/collections/${String(id)}`}
        />
      </Card>
      <DeletePanel publication={publication} />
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
