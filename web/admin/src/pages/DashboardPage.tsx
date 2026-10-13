import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useStartScan } from '../api/libraries';
import { useHealth } from '../api/system';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatBytes, formatDateTime, formatNumber } from '../components/format';
import { LibraryStatus } from '../components/LibraryStatus';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';

export function DashboardPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const health = useHealth();
  const scan = useStartScan();
  return (
    <Page
      title={t('dashboard.title')}
      description={t('dashboard.description')}
      actions={
        <button
          type="button"
          className={styles.primary}
          disabled={scan.isPending}
          onClick={() => {
            scan.mutate(null);
          }}
        >
          {t('scans.scanAll')}
        </button>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <Card title={t('dashboard.libraries')}>
        <QueryState query={libraries}>
          {(items) =>
            items.length === 0 ? (
              <p className={styles.muted}>{t('libraries.empty')}</p>
            ) : (
              <ul className={styles.grid} data-testid="dashboard-libraries">
                {items.map((library) => (
                  <li key={library.id} className={styles.card} data-testid="library-card">
                    <div className={styles.cardHeader}>
                      <h3>
                        <Link to={`/libraries/${String(library.id)}`}>{library.name}</Link>
                      </h3>
                      <LibraryStatus library={library} />
                    </div>
                    <dl className={styles.definitions}>
                      <dt>{t('library.counts.publications')}</dt>
                      <dd>{formatNumber(library.counts.publications)}</dd>
                      <dt>{t('library.counts.missing')}</dt>
                      <dd>{formatNumber(library.counts.missing)}</dd>
                      <dt>{t('library.counts.failed')}</dt>
                      <dd>{formatNumber(library.counts.failed)}</dd>
                      <dt>{t('library.lastScan')}</dt>
                      <dd>
                        {library.lastScan === null
                          ? t('library.neverScanned')
                          : formatDateTime(
                              library.lastScan.completedAt ?? library.lastScan.startedAt,
                            )}
                      </dd>
                    </dl>
                  </li>
                ))}
              </ul>
            )
          }
        </QueryState>
      </Card>
      <Card
        title={t('health.title')}
        actions={<Link to="/health">{t('dashboard.healthDetails')}</Link>}
      >
        <QueryState query={health}>
          {(report) => (
            <dl className={styles.definitions}>
              <dt>{t('health.status')}</dt>
              <dd>
                <span
                  className={
                    report.status === 'healthy' ? styles.badgeSuccess : styles.badgeWarning
                  }
                >
                  {t(`health.statuses.${report.status === 'healthy' ? 'healthy' : 'degraded'}`)}
                </span>
              </dd>
              <dt>{t('health.version')}</dt>
              <dd>{report.version}</dd>
              <dt>{t('health.diskFree')}</dt>
              <dd>{formatBytes(report.disk.freeBytes)}</dd>
            </dl>
          )}
        </QueryState>
      </Card>
    </Page>
  );
}
