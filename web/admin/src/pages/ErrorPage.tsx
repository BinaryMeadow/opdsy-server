import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { isRouteErrorResponse, Link, useRouteError } from 'react-router';
import { Page } from '../components/Page';
import { Shell } from '../components/Shell';
import styles from '../styles/ui.module.css';
import { Icon } from '../components/Icon';

export function NotFoundPage(): ReactNode {
  const { t } = useTranslation();
  return (
    <Page
      icon="warning"
      title={t('errors.notFoundTitle')}
      description={t('errors.notFoundMessage')}
    >
      <div>
        <Link className={styles.primary} to="/">
          <Icon name="home" size={18} />
          {t('errors.backToDashboard')}
        </Link>
      </div>
    </Page>
  );
}

export function ErrorPage(): ReactNode {
  const { t } = useTranslation();
  const error = useRouteError();
  const notFound = isRouteErrorResponse(error) && error.status === 404;
  return (
    <Shell>
      {notFound ? (
        <NotFoundPage />
      ) : (
        <Page title={t('errors.unexpectedTitle')} description={t('errors.unexpectedMessage')}>
          <div className={styles.row}>
            <button
              type="button"
              className={styles.primary}
              onClick={() => {
                window.location.reload();
              }}
            >
              <Icon name="retry" size={18} />
              {t('errors.reload')}
            </button>
            <Link className={styles.button} to="/">
              <Icon name="home" size={18} />
              {t('errors.backToDashboard')}
            </Link>
          </div>
        </Page>
      )}
    </Shell>
  );
}
