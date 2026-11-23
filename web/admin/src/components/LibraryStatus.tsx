import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { LibraryScanProgress, LibrarySummary } from '../api/types';
import styles from '../styles/ui.module.css';
import local from './LibraryStatus.module.css';
import { formatNumber } from './format';

type Translate = ReturnType<typeof useTranslation>['t'];

const MINUTE = 60;
const HOUR = 3600;

function remaining(t: Translate, seconds: number | null): string | null {
  if (seconds === null) {
    return null;
  }
  if (seconds < MINUTE) {
    return t('library.status.remainingSoon');
  }
  if (seconds < HOUR) {
    return t('library.status.remainingMinutes', { count: Math.round(seconds / MINUTE) });
  }
  return t('library.status.remainingHours', {
    hours: Math.floor(seconds / HOUR),
    minutes: Math.round((seconds % HOUR) / MINUTE),
  });
}

function describe(t: Translate, progress: LibraryScanProgress): string {
  if (progress.phase === 'Finishing') {
    return t('library.status.finishing');
  }
  const counts = t(
    progress.totalIsExact ? 'library.status.progressExact' : 'library.status.progressEstimate',
    { processed: formatNumber(progress.processed), total: formatNumber(progress.total) },
  );
  const eta = remaining(t, progress.secondsRemaining);
  return eta === null ? counts : `${counts}, ${eta}`;
}

function ScanProgress({ progress }: { progress: LibraryScanProgress }): ReactNode {
  const { t } = useTranslation();
  const finishing = progress.phase === 'Finishing';
  return (
    <span className={local.progress}>
      <progress
        className={styles.progress}
        max={Math.max(progress.total, 1)}
        value={finishing ? undefined : progress.processed}
        aria-label={t('library.status.progressLabel')}
      />
      <span className={styles.muted} data-testid="library-scan-progress">
        {describe(t, progress)}
      </span>
    </span>
  );
}

export function LibraryStatus({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  if (library.isOffline) {
    return <span className={styles.badgeDanger}>{t('library.status.offline')}</span>;
  }
  if (library.scanning) {
    const badge = (
      <span className={styles.badgeAccent} data-testid="library-scanning">
        {t('library.status.scanning')}
      </span>
    );
    return !library.progress ? (
      badge
    ) : (
      <span className={local.scanning}>
        {badge}
        <ScanProgress progress={library.progress} />
      </span>
    );
  }
  if (library.queued) {
    return <span className={styles.badgeWarning}>{t('library.status.queued')}</span>;
  }
  return <span className={styles.badgeSuccess}>{t('library.status.ready')}</span>;
}
