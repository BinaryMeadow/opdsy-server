import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useUpdateStatus } from '../api/system';
import styles from '../styles/ui.module.css';
import { CopyButton } from './CopyButton';
import noticeStyles from './UpdateNotice.module.css';

export function UpdateNotice(): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateStatus();
  const status = update.data;
  if (status?.enabled !== true || !status.updateAvailable) {
    return null;
  }
  return (
    <section
      className={noticeStyles.notice}
      aria-labelledby="update-notice-title"
      data-testid="update-notice"
    >
      <h2 id="update-notice-title" className={noticeStyles.title}>
        {t('update.available', { version: status.latestVersion ?? '' })}
      </h2>
      <p>{t('update.instructions')}</p>
      {status.upgradeCommand === null ? null : (
        <div className={styles.row}>
          <code className={styles.code}>{status.upgradeCommand}</code>
          <CopyButton value={status.upgradeCommand} label={t('update.copyCommand')} />
        </div>
      )}
      {status.releaseUrl === null ? null : (
        <a href={status.releaseUrl} rel="noreferrer">
          {t('update.releaseNotes')}
        </a>
      )}
    </section>
  );
}
