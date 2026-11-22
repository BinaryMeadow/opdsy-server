import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import styles from './GetTheApp.module.css';

const STORES = [
  {
    key: 'android',
    href: 'https://play.google.com/store/apps/details?id=com.opdsy',
    mark: (
      <path d="M3.5 18a8.5 8.5 0 0 1 17 0zM8.4 14.2a1.1 1.1 0 1 0 0 .01zM15.6 14.2a1.1 1.1 0 1 0 0 .01zM6.6 8.1l1.6 2.6-.9.5-1.6-2.6zM17.4 8.1l-1.6 2.6.9.5 1.6-2.6z" />
    ),
  },
  {
    key: 'apple',
    href: 'https://apps.apple.com/app/opdsy/id6827915459',
    mark: (
      <path d="M16.4 12.7c0-2 1.6-3 1.7-3.1-1-1.4-2.4-1.6-2.9-1.6-1.2-.1-2.4.7-3 .7s-1.6-.7-2.6-.7c-1.3 0-2.6.8-3.3 2-1.4 2.4-.4 6 1 8 .7 1 1.5 2 2.5 2s1.4-.6 2.6-.6 1.5.6 2.6.6 1.7-1 2.4-2c.8-1.1 1.1-2.2 1.1-2.3 0 0-2.1-.8-2.1-3zM14.6 6.5c.5-.7.9-1.6.8-2.5-.8 0-1.7.5-2.3 1.2-.5.6-.9 1.5-.8 2.4.9.1 1.8-.4 2.3-1.1z" />
    ),
  },
] as const;

export function GetTheApp(): ReactNode {
  const { t } = useTranslation();
  return (
    <aside className={styles.root} aria-labelledby="get-the-app">
      <p id="get-the-app" className={styles.title}>
        {t('getTheApp.title')}
      </p>
      <div className={styles.links}>
        {STORES.map((store) => (
          <a
            key={store.key}
            className={styles.link}
            href={store.href}
            rel="noopener noreferrer"
            aria-label={t(`getTheApp.${store.key}Label`)}
          >
            <svg
              className={styles.mark}
              viewBox="0 0 24 24"
              fill="currentColor"
              aria-hidden="true"
              focusable="false"
            >
              {store.mark}
            </svg>
            {t(`getTheApp.${store.key}`)}
          </a>
        ))}
      </div>
    </aside>
  );
}
