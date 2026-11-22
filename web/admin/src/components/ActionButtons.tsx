import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import { Status } from './Feedback';
import { Icon } from './Icon';

export function SaveRow({ pending, saved }: { pending: boolean; saved: boolean }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.row}>
      <button type="submit" className={styles.primary} disabled={pending}>
        <Icon name="check" size={18} />
        {t('access.save')}
      </button>
      <Status tone="success" message={saved ? t('common.saved') : null} />
    </div>
  );
}

interface ScanNowButtonProps {
  name: string;
  disabled: boolean;
  onScan: () => void;
}

export function ScanNowButton({ name, disabled, onScan }: ScanNowButtonProps): ReactNode {
  const { t } = useTranslation();
  return (
    <button
      type="button"
      className={styles.button}
      disabled={disabled}
      aria-label={t('scans.scanNamed', { name })}
      onClick={onScan}
    >
      <Icon name="sync" size={18} />
      {t('scans.scanNow')}
    </button>
  );
}
