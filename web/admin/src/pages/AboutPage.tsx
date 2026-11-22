import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useHealth } from '../api/system';
import { formatDateTime } from '../components/format';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { GuideCards } from './AboutGuide';
import { ChoosingCard, HybridCard, ModesCard, TemplatesCard } from './AboutModes';

const WAYS = [
  { key: 'upload', to: '/uploads' },
  { key: 'incoming', to: '/libraries' },
  { key: 'copy', to: '/scans' },
] as const;

function ServerCard(): ReactNode {
  const { t } = useTranslation();
  const health = useHealth();
  return (
    <Card title={t('about.server.title')} icon="server">
      <div className={styles.stack}>
        <p>{t('about.server.intro')}</p>
        {health.data === undefined ? null : (
          <dl className={styles.definitions}>
            <dt>{t('health.version')}</dt>
            <dd>
              <code>{health.data.version}</code>
            </dd>
            <dt>{t('about.server.running')}</dt>
            <dd>{formatDateTime(health.data.startedAt)}</dd>
          </dl>
        )}
        <p>
          <Link to="/health">{t('about.server.health')}</Link>
        </p>
      </div>
    </Card>
  );
}

function AddingBooksCard(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('about.adding.title')} icon="upload">
      <div className={styles.stack}>
        <p>{t('about.adding.intro')}</p>
        <ul className={styles.stack}>
          {WAYS.map((way) => (
            <li key={way.key}>
              <strong>
                <Link to={way.to}>{t(`about.adding.${way.key}.title`)}</Link>
              </strong>
              {t('about.adding.separator')}
              {t(`about.adding.${way.key}.text`)}
            </li>
          ))}
        </ul>
      </div>
    </Card>
  );
}

export function AboutPage(): ReactNode {
  const { t } = useTranslation();
  return (
    <Page icon="info" title={t('about.title')} description={t('about.description')}>
      <ServerCard />
      <GuideCards />
      <ModesCard />
      <ChoosingCard />
      <AddingBooksCard />
      <TemplatesCard />
      <HybridCard />
    </Page>
  );
}
