import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { catalogueLinks, OpdsQr, OpdsUrls } from '../components/OpdsLinks';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';

export function ConnectReaderCard(): ReactNode {
  const { t } = useTranslation();
  const links = catalogueLinks();
  return (
    <Card title={t('opds.title')} icon="link">
      <p className={styles.muted}>{t('opds.description')}</p>
      <div className={formStyles.split}>
        <OpdsUrls links={links} />
        <OpdsQr links={links} />
      </div>
    </Card>
  );
}
