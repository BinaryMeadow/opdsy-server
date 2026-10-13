import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useStartScan } from '../api/libraries';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatNumber } from '../components/format';
import { LibraryStatus } from '../components/LibraryStatus';
import { OpdsUrls } from '../components/OpdsLinks';
import { Page } from '../components/Page';
import styles from '../styles/ui.module.css';

export function LibrariesPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const scan = useStartScan();
  return (
    <Page
      title={t('libraries.title')}
      description={t('libraries.description')}
      actions={
        <Link className={styles.primary} to="/libraries/new">
          {t('libraries.add')}
        </Link>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <QueryState query={libraries}>
        {(items) =>
          items.length === 0 ? (
            <p className={styles.muted}>{t('libraries.empty')}</p>
          ) : (
            <ul className={styles.list}>
              {items.map((library) => (
                <li key={library.id} className={styles.card} data-testid="library-card">
                  <div className={styles.cardHeader}>
                    <h2>{library.name}</h2>
                    <LibraryStatus library={library} />
                  </div>
                  <dl className={styles.definitions}>
                    <dt>{t('library.root')}</dt>
                    <dd>
                      <code>{library.rootPath}</code>
                    </dd>
                    <dt>{t('organisation.mode')}</dt>
                    <dd>{t(`organisation.modes.${library.mode}.title`)}</dd>
                    <dt>{t('library.access')}</dt>
                    <dd>
                      {library.allowAnonymous ? t('library.anonymousAllowed') : null}
                      {!library.allowAnonymous && library.restricted
                        ? t('library.restrictedAccess')
                        : null}
                      {!library.allowAnonymous && !library.restricted
                        ? t('library.allUsers')
                        : null}
                    </dd>
                    <dt>{t('library.counts.publications')}</dt>
                    <dd>{formatNumber(library.counts.publications)}</dd>
                  </dl>
                  <OpdsUrls library={library} />
                  <div className={styles.row}>
                    <Link
                      className={styles.button}
                      to={`/libraries/${String(library.id)}`}
                      aria-label={t('libraries.manageNamed', { name: library.name })}
                    >
                      {t('libraries.manage')}
                    </Link>
                    <button
                      type="button"
                      className={styles.button}
                      disabled={library.scanning || library.queued || scan.isPending}
                      aria-label={t('scans.scanNamed', { name: library.name })}
                      onClick={() => {
                        scan.mutate(library.id);
                      }}
                    >
                      {t('scans.scanNow')}
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )
        }
      </QueryState>
    </Page>
  );
}
