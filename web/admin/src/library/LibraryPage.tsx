import type { ReactNode } from 'react';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import ui from '../styles/ui.module.css';
import styles from './library.module.css';

interface LibraryPageProps {
  title: string;
  eyebrow?: string;
  description?: string | undefined;
  count?: string | undefined;
  actions?: ReactNode;
  hideHeading?: boolean;
  children: ReactNode;
}

export function LibraryPage({
  title,
  eyebrow,
  description,
  count,
  actions,
  hideHeading = false,
  children,
}: LibraryPageProps): ReactNode {
  const { t } = useTranslation();
  useEffect(() => {
    document.title = t('library.documentTitle', { page: title });
  }, [t, title]);
  return (
    <div className={styles.page}>
      <div className={hideHeading ? ui.visuallyHidden : styles.heading}>
        <div>
          {eyebrow === undefined ? null : <span className={styles.eyebrow}>{eyebrow}</span>}
          <div className={styles.titleRow}>
            <h1>{title}</h1>
            {count === undefined ? null : (
              <span className={styles.countBadge} aria-live="polite">
                {count}
              </span>
            )}
          </div>
          {description === undefined ? null : <p className={ui.muted}>{description}</p>}
        </div>
        {actions === undefined ? null : <div className={ui.row}>{actions}</div>}
      </div>
      {children}
    </div>
  );
}
