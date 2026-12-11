import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from './library.module.css';

export function ReadBadge({ small = false }: { small?: boolean }): ReactNode {
  const { t } = useTranslation();
  return (
    <span className={small ? styles.readChip : styles.readBadge}>
      {t('library.progress.finished')}
    </span>
  );
}
