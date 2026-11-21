import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useStartScan } from '../api/libraries';
import { ScanNowButton } from '../components/ActionButtons';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatNumber } from '../components/format';
import { LibraryStatus } from '../components/LibraryStatus';
import { Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { Icon } from '../components/Icon';
import { libraryKindIcon } from '../components/navigation';

export function LibrariesPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const scan = useStartScan();
  return (
    <Page
      title={t('libraries.title')}
      icon="library"
      description={t('libraries.description')}
      actions={
        <Link className={styles.primary} to="/libraries/new">
          <Icon name="plus" size={18} />
          {t('libraries.add')}
        </Link>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <p className={styles.muted}>
        {t('libraries.oneCatalogue')} <Link to="/settings">{t('libraries.oneCatalogueLink')}</Link>
      </p>
      <QueryState query={libraries}>
        {(items) =>
          items.length === 0 ? (
            <EmptyState
              icon="library"
              title={t('libraries.empty')}
              action={
                <Link className={styles.primary} to="/libraries/new">
                  <Icon name="plus" size={18} />
                  {t('libraries.add')}
                </Link>
              }
            />
          ) : (
            <ul className={styles.grid}>
              {items.map((library) => (
                <li key={library.id} className={styles.card} data-testid="library-card">
                  <div className={styles.cardHeader}>
                    <div className={styles.cardTitle}>
                      <span className={styles.iconChip} data-testid="library-kind-icon">
                        <Icon name={libraryKindIcon(library.kind)} size={20} />
                      </span>
                      <h2>{library.name}</h2>
                    </div>
                    <LibraryStatus library={library} />
                  </div>
                  <dl className={styles.definitions}>
                    <dt>{t('library.root')}</dt>
                    <dd>
                      <code>{library.rootPath}</code>
                    </dd>
                    <dt>{t('library.kind')}</dt>
                    <dd>{t(`library.kinds.${library.kind}`)}</dd>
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
                  <div className={styles.row}>
                    <Link
                      className={styles.button}
                      to={`/libraries/${String(library.id)}`}
                      aria-label={t('libraries.manageNamed', { name: library.name })}
                    >
                      <Icon name="edit" size={18} />
                      {t('libraries.manage')}
                    </Link>
                    <ScanNowButton
                      name={library.name}
                      disabled={library.scanning || library.queued || scan.isPending}
                      onScan={() => {
                        scan.mutate(library.id);
                      }}
                    />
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
