import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibrarySummary } from '../api/types';
import styles from '../styles/ui.module.css';

export function LibraryStatus({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  if (library.isOffline) {
    return <span className={styles.badgeDanger}>{t('library.status.offline')}</span>;
  }
  if (library.scanning) {
    return (
      <span className={styles.badgeAccent} data-testid="library-scanning">
        {t('library.status.scanning')}
      </span>
    );
  }
  if (library.queued) {
    return <span className={styles.badgeWarning}>{t('library.status.queued')}</span>;
  }
  return <span className={styles.badgeSuccess}>{t('library.status.ready')}</span>;
}
