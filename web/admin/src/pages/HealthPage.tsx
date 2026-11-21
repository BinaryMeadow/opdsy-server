import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useHealth } from '../api/system';
import type { Health } from '../api/types';
import { QueryState } from '../components/Feedback';
import { formatBytes, formatDateTime, formatNumber } from '../components/format';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { TableWrap } from '../components/TableWrap';

function uptime(seconds: number): { days: number; hours: number; minutes: number } {
  return {
    days: Math.floor(seconds / 86_400),
    hours: Math.floor((seconds % 86_400) / 3600),
    minutes: Math.floor((seconds % 3600) / 60),
  };
}

function Overview({ health }: { health: Health }): ReactNode {
  const { t } = useTranslation();
  const healthy = health.status.toLowerCase() === 'healthy';
  return (
    <dl className={styles.definitions} data-testid="health-overview">
      <dt>{t('health.status')}</dt>
      <dd>
        <span className={healthy ? styles.badgeSuccess : styles.badgeWarning}>
          {t(`health.statuses.${healthy ? 'healthy' : 'degraded'}`)}
        </span>
      </dd>
      <dt>{t('health.database')}</dt>
      <dd>{health.database ? t('health.ok') : t('health.unavailable')}</dd>
      <dt>{t('health.version')}</dt>
      <dd>
        <code>{health.version}</code>
      </dd>
      <dt>{t('health.started')}</dt>
      <dd>{formatDateTime(health.startedAt)}</dd>
      <dt>{t('health.uptime')}</dt>
      <dd>{t('health.uptimeValue', uptime(health.uptimeSeconds))}</dd>
      <dt>{t('health.diskFree')}</dt>
      <dd>
        {health.disk.freeBytes === null || health.disk.totalBytes === null
          ? t('health.unknown')
          : t('health.diskValue', {
              free: formatBytes(health.disk.freeBytes),
              total: formatBytes(health.disk.totalBytes),
            })}
      </dd>
    </dl>
  );
}

export function HealthPage(): ReactNode {
  const { t } = useTranslation();
  const health = useHealth();
  return (
    <Page icon="pulse" title={t('health.title')} description={t('health.description')}>
      <QueryState query={health}>
        {(data) => (
          <>
            <Card title={t('health.overview')} icon="pulse">
              <Overview health={data} />
            </Card>
            <Card title={t('health.libraries')} icon="library">
              <TableWrap label={t('health.libraries')}>
                <table className={styles.table}>
                  <caption className={styles.visuallyHidden}>{t('health.libraries')}</caption>
                  <thead>
                    <tr>
                      <th scope="col">{t('library.name')}</th>
                      <th scope="col">{t('library.root')}</th>
                      <th scope="col">{t('health.mounted')}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.libraries.map((library) => (
                      <tr key={library.id}>
                        <td>{library.name}</td>
                        <td>
                          <code>{library.rootPath}</code>
                        </td>
                        <td>
                          <span
                            className={library.mounted ? styles.badgeSuccess : styles.badgeDanger}
                          >
                            {library.mounted ? t('health.ok') : t('health.notMounted')}
                          </span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </TableWrap>
              <p className={styles.caption}>
                {t('health.libraryCount', {
                  count: data.libraries.length,
                  formatted: formatNumber(data.libraries.length),
                })}
              </p>
            </Card>
          </>
        )}
      </QueryState>
    </Page>
  );
}
