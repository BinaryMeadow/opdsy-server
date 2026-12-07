import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useUpdateStatus } from '../api/system';
import type { UpdateStatus } from '../api/types';
import { QueryState } from '../components/Feedback';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';
import version from './VersionPage.module.css';

export function VersionBadge({ status }: { status: UpdateStatus }): ReactNode {
  const { t } = useTranslation();
  if (!status.enabled) {
    return <span className={styles.badge}>{t('version.checksOff')}</span>;
  }
  if (status.checkFailed) {
    return <span className={styles.badgeDanger}>{t('version.checkFailed')}</span>;
  }
  return status.updateAvailable ? (
    <span className={styles.badgeAccent}>{t('version.available')}</span>
  ) : (
    <span className={styles.badgeSuccess}>{t('version.upToDate')}</span>
  );
}

function VersionSummary({ status }: { status: UpdateStatus }): ReactNode {
  const { t } = useTranslation();
  return (
    <dl className={styles.definitions}>
      <dt>{t('version.current')}</dt>
      <dd>
        <code>{status.currentVersion}</code>
      </dd>
      {status.updateAvailable ? (
        <>
          <dt>{t('version.latest')}</dt>
          <dd>
            <strong className={version.highlight} data-testid="update-notice">
              {t('version.newAvailable', { version: status.latestVersion ?? '' })}
            </strong>
          </dd>
        </>
      ) : (
        <>
          <dt>{t('version.status')}</dt>
          <dd>
            <VersionBadge status={status} />
          </dd>
        </>
      )}
    </dl>
  );
}

export function VersionCard(): ReactNode {
  const { t } = useTranslation();
  const status = useUpdateStatus();
  return (
    <Card
      title={t('version.title')}
      icon="sync"
      actions={<Link to="/version">{t('version.details')}</Link>}
    >
      <QueryState query={status}>{(data) => <VersionSummary status={data} />}</QueryState>
    </Card>
  );
}
