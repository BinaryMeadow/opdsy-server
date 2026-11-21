import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useScans } from '../api/libraries';
import { EmptyState } from '../components/EmptyState';
import { QueryState } from '../components/Feedback';
import { formatDateTime, formatNumber } from '../components/format';
import type { IconName } from '../components/Icon';
import { Icon } from '../components/Icon';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';
import dashboard from './DashboardPage.module.css';

export function Activity(): ReactNode {
  const { t } = useTranslation();
  const scans = useScans();
  return (
    <Card title={t('dashboard.activity')} icon="activity">
      <QueryState query={scans}>
        {(status) =>
          status.history.length === 0 ? (
            <EmptyState icon="radar" title={t('scans.noHistory')} />
          ) : (
            <ol className={dashboard.activity}>
              {status.history.slice(0, 5).map((item) => (
                <li key={item.id} className={dashboard.activityItem}>
                  <span
                    className={
                      item.filesFailed > 0 ? dashboard.activityIconWarning : dashboard.activityIcon
                    }
                  >
                    <Icon name={item.filesFailed > 0 ? 'warning' : 'radar'} size={18} />
                  </span>
                  <span className={dashboard.activityText}>
                    <span className={dashboard.activityTitle}>{item.libraryName}</span>
                    <span className={styles.caption}>
                      {item.completedAt === null
                        ? t('scans.inProgress')
                        : formatDateTime(item.completedAt)}
                    </span>
                  </span>
                  <span className={dashboard.activityMeta}>
                    {t('dashboard.filesRead', {
                      count: item.filesProcessed,
                      formatted: formatNumber(item.filesProcessed),
                    })}
                    {item.filesFailed > 0 ? (
                      <span className={styles.badgeWarning}>
                        {t('dashboard.filesFailed', {
                          count: item.filesFailed,
                          formatted: formatNumber(item.filesFailed),
                        })}
                      </span>
                    ) : null}
                  </span>
                </li>
              ))}
            </ol>
          )
        }
      </QueryState>
    </Card>
  );
}

const QUICK_ACTIONS: readonly { to: string; icon: IconName; key: string }[] = [
  { to: '/libraries/new', icon: 'plus', key: 'libraries.add' },
  { to: '/users', icon: 'user-plus', key: 'users.add' },
  { to: '/publications', icon: 'search', key: 'dashboard.searchPublications' },
  { to: '/data', icon: 'database', key: 'nav.data' },
];

export function QuickActions(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('dashboard.quickActions')} icon="sparkle">
      <ul className={dashboard.actions}>
        {QUICK_ACTIONS.map((action) => (
          <li key={action.to}>
            <Link to={action.to} className={dashboard.action}>
              <span className={dashboard.actionIcon}>
                <Icon name={action.icon} size={18} />
              </span>
              <span className={dashboard.actionLabel}>{t(action.key)}</span>
              <Icon name="chevron" size={16} className={styles.flip} />
            </Link>
          </li>
        ))}
      </ul>
    </Card>
  );
}
