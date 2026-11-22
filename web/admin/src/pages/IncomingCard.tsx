import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useCheckIncoming, useIncomingStatus } from '../api/incoming';
import type { IncomingStatus } from '../api/incoming';
import type { LibrarySummary } from '../api/types';
import { QueryState, Status } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';

function Summary({ status }: { status: IncomingStatus }): ReactNode {
  const { t } = useTranslation();
  if (!status.exists) {
    return <Status tone="danger" message={t('incoming.missing')} />;
  }
  return (
    <>
      <p className={styles.muted}>
        {status.filedAt === null
          ? t('incoming.nothingFiled')
          : t('incoming.filed', { count: status.filed, when: formatDateTime(status.filedAt) })}
      </p>
      {status.settling > 0 ? (
        <p className={styles.muted}>{t('incoming.settling', { count: status.settling })}</p>
      ) : null}
      {status.waiting.length === 0 ? null : (
        <>
          <p>{t('incoming.waiting', { count: status.waiting.length })}</p>
          <table className={styles.table}>
            <thead>
              <tr>
                <th scope="col">{t('incoming.file')}</th>
                <th scope="col">{t('incoming.reason')}</th>
              </tr>
            </thead>
            <tbody>
              {status.waiting.map((file) => (
                <tr key={file.path}>
                  <td>
                    <code>{file.path}</code>
                  </td>
                  <td>{file.reason}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </>
  );
}

function Configured({ libraryId }: { libraryId: number }): ReactNode {
  const { t } = useTranslation();
  const status = useIncomingStatus(libraryId);
  const check = useCheckIncoming(libraryId);
  return (
    <Card
      title={t('incoming.title')}
      icon="inbox"
      actions={
        <button
          type="button"
          className={styles.button}
          disabled={check.isPending}
          onClick={() => {
            check.mutate();
          }}
        >
          {t('incoming.check')}
        </button>
      }
    >
      <QueryState query={status}>
        {(current) => (
          <div className={styles.stack}>
            <p>
              {t('incoming.explain')} <code>{current.path}</code>
            </p>
            <Summary status={current} />
          </div>
        )}
      </QueryState>
    </Card>
  );
}

export function IncomingCard({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  if (library.incomingPath !== null) {
    return <Configured libraryId={library.id} />;
  }
  return (
    <Card title={t('incoming.title')} icon="inbox">
      <p className={styles.muted}>
        {t('incoming.none')}{' '}
        {library.editable ? (
          <Link to={`/libraries/${String(library.id)}`}>{t('incoming.setUp')}</Link>
        ) : (
          t('incoming.setUpConfig')
        )}
      </p>
    </Card>
  );
}
