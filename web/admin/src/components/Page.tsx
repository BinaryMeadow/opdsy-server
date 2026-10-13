import type { ReactNode } from 'react';
import { useEffect, useId } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';

interface PageProps {
  title: string;
  description?: string;
  actions?: ReactNode;
  children: ReactNode;
}

export function Page({ title, description, actions, children }: PageProps): ReactNode {
  const { t } = useTranslation();
  useEffect(() => {
    document.title = t('app.documentTitle', { page: title });
  }, [t, title]);
  return (
    <div className={styles.page}>
      <div className={styles.pageHeader}>
        <div className={styles.pageIntro}>
          <h1>{title}</h1>
          {description === undefined ? null : <p className={styles.muted}>{description}</p>}
        </div>
        {actions === undefined ? null : <div className={styles.row}>{actions}</div>}
      </div>
      {children}
    </div>
  );
}

interface CardProps {
  title: string;
  actions?: ReactNode;
  children: ReactNode;
  headingLevel?: 2 | 3;
}

export function Card({ title, actions, children, headingLevel = 2 }: CardProps): ReactNode {
  const id = useId();
  return (
    <section className={styles.card} aria-labelledby={id}>
      <div className={styles.cardHeader}>
        {headingLevel === 2 ? <h2 id={id}>{title}</h2> : <h3 id={id}>{title}</h3>}
        {actions === undefined ? null : <div className={styles.row}>{actions}</div>}
      </div>
      {children}
    </section>
  );
}
