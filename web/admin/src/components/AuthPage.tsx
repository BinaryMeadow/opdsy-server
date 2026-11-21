import type { ReactNode } from 'react';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import auth from './AuthPage.module.css';
import { cx } from './format';

interface AuthPageProps {
  title: string;
  description: string;
  wide?: boolean;
  children: ReactNode;
}

export function AuthPage({ title, description, wide = false, children }: AuthPageProps): ReactNode {
  const { t } = useTranslation();
  useEffect(() => {
    document.title = t('app.documentTitle', { page: title });
  }, [t, title]);
  return (
    <div className={auth.wrap}>
      <div className={cx(auth.panel, wide ? auth.wide : auth.card)}>
        <div className={auth.header}>
          <img className={auth.logo} src="/branding/icon" alt="" width={64} height={64} />
          <span className={auth.product}>{t('app.name')}</span>
          <h1 className={auth.title}>{title}</h1>
          <p className={cx(styles.muted, auth.description)}>{description}</p>
        </div>
        {children}
      </div>
    </div>
  );
}
