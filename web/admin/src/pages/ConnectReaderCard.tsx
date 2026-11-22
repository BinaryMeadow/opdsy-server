import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { catalogueLinks, OpdsUrls } from '../components/OpdsLinks';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';

export function ConnectReaderCard(): ReactNode {
  const { t } = useTranslation();
  const links = catalogueLinks();
  return (
    <Card title={t('opds.title')} icon="link">
      <p className={styles.muted}>{t('opds.description')}</p>
      <OpdsUrls links={links} />
    </Card>
  );
}
