import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';

interface PagerProps {
  total: number;
  skip: number;
  take: number;
  onChange: (skip: number) => void;
}

export function Pager({ total, skip, take, onChange }: PagerProps): ReactNode {
  const { t } = useTranslation();
  if (total <= take) {
    return null;
  }
  const page = Math.floor(skip / take) + 1;
  const pages = Math.max(1, Math.ceil(total / take));
  return (
    <nav className={styles.row} aria-label={t('pager.label')}>
      <button
        type="button"
        className={styles.button}
        disabled={page <= 1}
        onClick={() => {
          onChange(Math.max(0, skip - take));
        }}
      >
        {t('pager.previous')}
      </button>
      <span className={styles.muted}>{t('pager.position', { page, pages })}</span>
      <button
        type="button"
        className={styles.button}
        disabled={page >= pages}
        onClick={() => {
          onChange(skip + take);
        }}
      >
        {t('pager.next')}
      </button>
    </nav>
  );
}
