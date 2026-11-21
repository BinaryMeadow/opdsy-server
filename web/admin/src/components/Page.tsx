import type { ReactNode } from 'react';
import { useEffect, useId } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import type { IconName } from './Icon';
import { Icon } from './Icon';

interface PageProps {
  title: string;
  description?: string;
  documentTitle?: string;
  icon?: IconName;
  actions?: ReactNode;
  children: ReactNode;
}

export function Page({
  title,
  description,
  documentTitle,
  icon,
  actions,
  children,
}: PageProps): ReactNode {
  const { t } = useTranslation();
  const pageTitle = documentTitle ?? title;
  useEffect(() => {
    document.title = t('app.documentTitle', { page: pageTitle });
  }, [t, pageTitle]);
  return (
    <div className={styles.page}>
      <div className={styles.pageHeader}>
        <div className={styles.pageHeading}>
          {icon === undefined ? null : (
            <span className={styles.pageIcon}>
              <Icon name={icon} size={24} />
            </span>
          )}
          <div className={styles.pageIntro}>
            <h1>{title}</h1>
            {description === undefined ? null : <p className={styles.muted}>{description}</p>}
          </div>
        </div>
        {actions === undefined ? null : <div className={styles.pageActions}>{actions}</div>}
      </div>
      {children}
    </div>
  );
}

interface CardProps {
  title: string;
  icon?: IconName;
  actions?: ReactNode;
  children: ReactNode;
  headingLevel?: 2 | 3;
}

export function Card({ title, icon, actions, children, headingLevel = 2 }: CardProps): ReactNode {
  const id = useId();
  return (
    <section className={styles.card} aria-labelledby={id}>
      <div className={styles.cardHeader}>
        <div className={styles.cardTitle}>
          {icon === undefined ? null : (
            <span className={styles.iconChip}>
              <Icon name={icon} size={18} />
            </span>
          )}
          {headingLevel === 2 ? <h2 id={id}>{title}</h2> : <h3 id={id}>{title}</h3>}
        </div>
        {actions === undefined ? null : <div className={styles.row}>{actions}</div>}
      </div>
      {children}
    </section>
  );
}
