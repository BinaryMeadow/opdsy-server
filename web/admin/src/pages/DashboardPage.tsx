import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useScans, useStartScan } from '../api/libraries';
import { useSession } from '../api/session';
import { useHealth } from '../api/system';
import type { LibrarySummary, ScanHistoryItem } from '../api/types';
import { useUsers } from '../api/users';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatBytes, formatDateTime, formatNumber } from '../components/format';
import type { IconName } from '../components/Icon';
import { Icon } from '../components/Icon';
import { LibraryStatus } from '../components/LibraryStatus';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { Activity, QuickActions } from './DashboardActivity';
import dashboard from './DashboardPage.module.css';

interface StatProps {
  to: string;
  icon: IconName;
  label: string;
  value: string | null;
}

function Stat({ to, icon, label, value }: StatProps): ReactNode {
  return (
    <li>
      <Link to={to} className={dashboard.stat}>
        <span className={dashboard.statIcon}>
          <Icon name={icon} size={22} />
        </span>
        <span className={dashboard.statText}>
          <span className={dashboard.statLabel}>{label}</span>
          {value === null ? (
            <span className={dashboard.statPending} />
          ) : (
            <span className={dashboard.statValue}>{value}</span>
          )}
        </span>
      </Link>
    </li>
  );
}

function lastScanText(
  history: readonly ScanHistoryItem[] | undefined,
  never: string,
): string | null {
  if (history === undefined) {
    return null;
  }
  const latest = history.find((item) => item.completedAt !== null);
  return latest === undefined ? never : formatDateTime(latest.completedAt);
}

function Stats(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const users = useUsers();
  const scans = useScans();
  const publications = libraries.data?.reduce((sum, item) => sum + item.counts.publications, 0);
  return (
    <ul className={dashboard.stats} aria-label={t('dashboard.summary')}>
      <Stat
        to="/libraries"
        icon="library"
        label={t('nav.libraries')}
        value={libraries.data === undefined ? null : formatNumber(libraries.data.length)}
      />
      <Stat
        to="/publications"
        icon="publications"
        label={t('nav.publications')}
        value={publications === undefined ? null : formatNumber(publications)}
      />
      <Stat
        to="/users"
        icon="users"
        label={t('nav.users')}
        value={users.data === undefined ? null : formatNumber(users.data.length)}
      />
      <Stat
        to="/scans"
        icon="radar"
        label={t('dashboard.lastScan')}
        value={lastScanText(scans.data?.history, t('library.neverScanned'))}
      />
    </ul>
  );
}

function LibraryTile({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  return (
    <li className={dashboard.library} data-testid="library-card">
      <div className={dashboard.libraryHeader}>
        <h3 className={dashboard.libraryName}>
          <Link to={`/libraries/${String(library.id)}`}>{library.name}</Link>
        </h3>
        <LibraryStatus library={library} />
      </div>
      <dl className={dashboard.libraryCounts}>
        <div>
          <dt>{t('library.counts.publications')}</dt>
          <dd>{formatNumber(library.counts.publications)}</dd>
        </div>
        <div>
          <dt>{t('library.counts.missing')}</dt>
          <dd>{formatNumber(library.counts.missing)}</dd>
        </div>
        <div>
          <dt>{t('library.counts.failed')}</dt>
          <dd>{formatNumber(library.counts.failed)}</dd>
        </div>
      </dl>
      <p className={styles.caption}>
        {library.lastScan === null
          ? t('library.neverScanned')
          : t('dashboard.lastScanned', {
              date: formatDateTime(library.lastScan.completedAt ?? library.lastScan.startedAt),
            })}
      </p>
    </li>
  );
}

function Libraries(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  return (
    <Card
      title={t('dashboard.libraries')}
      icon="library"
      actions={
        <Link className={styles.ghost} to="/libraries">
          {t('dashboard.viewAll')}
          <Icon name="chevron" size={16} className={styles.flip} />
        </Link>
      }
    >
      <QueryState query={libraries}>
        {(items) =>
          items.length === 0 ? (
            <EmptyState
              icon="library"
              title={t('libraries.empty')}
              message={t('libraries.addDescription')}
              action={
                <Link className={styles.primary} to="/libraries/new">
                  <Icon name="plus" size={18} />
                  {t('libraries.add')}
                </Link>
              }
            />
          ) : (
            <ul className={dashboard.libraries} data-testid="dashboard-libraries">
              {items.map((library) => (
                <LibraryTile key={library.id} library={library} />
              ))}
            </ul>
          )
        }
      </QueryState>
    </Card>
  );
}

function Health(): ReactNode {
  const { t } = useTranslation();
  const health = useHealth();
  return (
    <Card
      title={t('health.title')}
      icon="pulse"
      actions={<Link to="/health">{t('dashboard.healthDetails')}</Link>}
    >
      <QueryState query={health}>
        {(report) => (
          <dl className={styles.definitions}>
            <dt>{t('health.status')}</dt>
            <dd>
              <span
                className={
                  report.status.toLowerCase() === 'healthy'
                    ? styles.badgeSuccess
                    : styles.badgeWarning
                }
              >
                {t(
                  `health.statuses.${report.status.toLowerCase() === 'healthy' ? 'healthy' : 'degraded'}`,
                )}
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
  );
}

export function DashboardPage(): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const scan = useStartScan();
  const name = session.data?.displayName ?? session.data?.userName;
  return (
    <Page
      title={
        name === null || name === undefined
          ? t('dashboard.title')
          : t('dashboard.welcome', { name })
      }
      documentTitle={t('dashboard.title')}
      description={t('dashboard.description')}
      icon="home"
      actions={
        <>
          <Link className={styles.button} to="/libraries/new">
            <Icon name="plus" size={18} />
            {t('libraries.add')}
          </Link>
          <button
            type="button"
            className={styles.primary}
            disabled={scan.isPending}
            onClick={() => {
              scan.mutate(null);
            }}
          >
            <Icon name="sync" size={18} />
            {t('scans.scanAll')}
          </button>
        </>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <Stats />
      <div className={dashboard.columns}>
        <div className={dashboard.column}>
          <Libraries />
          <Activity />
        </div>
        <div className={dashboard.column}>
          <QuickActions />
          <Health />
        </div>
      </div>
    </Page>
  );
}
