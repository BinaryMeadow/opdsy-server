import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Paged } from '../components/Pager';
import { useLibraries, useScans, useStartScan } from '../api/libraries';
import type { LibrarySummary, ScanHistoryItem } from '../api/types';
import { ScanNowButton } from '../components/ActionButtons';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatDateTime, formatNumber } from '../components/format';
import { LibraryStatus } from '../components/LibraryStatus';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import local from './ScansPage.module.css';
import { FilesPanel } from './FilesPanel';
import { TableWrap } from '../components/TableWrap';
import { Icon } from '../components/Icon';

function LibraryScans({ libraries }: { libraries: readonly LibrarySummary[] }): ReactNode {
  const { t } = useTranslation();
  const scan = useStartScan();
  return (
    <div className={styles.stack}>
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <ul className={local.libraries}>
        {libraries.map((library) => (
          <li key={library.id} className={local.library} data-testid="scan-library">
            <div className={local.details}>
              <span className={local.name}>{library.name}</span>
              <span className={local.meta}>
                {t('scans.bookCount', {
                  count: library.counts.publications,
                  formatted: formatNumber(library.counts.publications),
                })}
                {' · '}
                {library.lastScan
                  ? t('scans.lastScanned', {
                      date: formatDateTime(
                        library.lastScan.completedAt ?? library.lastScan.startedAt,
                      ),
                    })
                  : t('scans.neverScanned')}
              </span>
            </div>
            <div className={local.actions}>
              <LibraryStatus library={library} />
              <ScanNowButton
                name={library.name}
                disabled={library.scanning || library.queued || library.isOffline || scan.isPending}
                onScan={() => {
                  scan.mutate(library.id);
                }}
              />
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}

function History({ items }: { items: readonly ScanHistoryItem[] }): ReactNode {
  const { t } = useTranslation();
  if (items.length === 0) {
    return <p className={styles.muted}>{t('scans.noHistory')}</p>;
  }
  return (
    <Paged items={items} take={10}>
      {(visible) => (
        <TableWrap label={t('scans.history')}>
          <table className={styles.table} data-testid="scan-history">
            <caption className={styles.visuallyHidden}>{t('scans.history')}</caption>
            <thead>
              <tr>
                <th scope="col">{t('scans.library')}</th>
                <th scope="col">{t('scans.started')}</th>
                <th scope="col">{t('scans.completed')}</th>
                <th scope="col">{t('scans.processed')}</th>
                <th scope="col">{t('scans.failed')}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((item) => (
                <tr key={item.id}>
                  <td>{item.libraryName}</td>
                  <td>{formatDateTime(item.startedAt)}</td>
                  <td>
                    {item.completedAt === null
                      ? t('scans.inProgress')
                      : formatDateTime(item.completedAt)}
                  </td>
                  <td>{formatNumber(item.filesProcessed)}</td>
                  <td>{formatNumber(item.filesFailed)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableWrap>
      )}
    </Paged>
  );
}

export function ScansPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const scans = useScans();
  const scanAll = useStartScan();
  return (
    <Page
      title={t('scans.title')}
      icon="radar"
      description={t('scans.description')}
      actions={
        <button
          type="button"
          className={styles.primary}
          disabled={scanAll.isPending}
          onClick={() => {
            scanAll.mutate(null);
          }}
        >
          <Icon name="sync" size={18} />
          {t('scans.scanAll')}
        </button>
      }
    >
      {scanAll.isError ? <ErrorMessage error={scanAll.error} /> : null}
      <Card title={t('scans.libraries')} icon="library">
        <QueryState query={libraries}>{(items) => <LibraryScans libraries={items} />}</QueryState>
      </Card>
      <Card title={t('scans.history')} icon="timer">
        <QueryState query={scans}>{(status) => <History items={status.history} />}</QueryState>
      </Card>
      <Card title={t('files.title')} icon="warning">
        <FilesPanel />
      </Card>
    </Page>
  );
}
