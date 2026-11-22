import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useHealth } from '../api/system';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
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
          </dl>
        )}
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
      <ModesCard />
      <ChoosingCard />
      <AddingBooksCard />
      <TemplatesCard />
      <HybridCard />
    </Page>
  );
}
