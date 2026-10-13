import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useFiles } from '../api/publications';
import type { FileState } from '../api/types';
import { QueryState } from '../components/Feedback';
import { formatBytes, formatDateTime } from '../components/format';
import { Pager } from '../components/Pager';
import styles from '../styles/ui.module.css';
import { TableWrap } from '../components/TableWrap';

const STATES: readonly FileState[] = ['missing', 'unindexed', 'stale'];

function FileTable({ state }: { state: FileState }): ReactNode {
  const { t } = useTranslation();
  const [skip, setSkip] = useState(0);
  const files = useFiles(state, skip);
  return (
    <QueryState query={files}>
      {(page) =>
        page.items.length === 0 ? (
          <p className={styles.muted} data-testid={`files-${state}-empty`}>
            {t(`files.empty.${state}`)}
          </p>
        ) : (
          <div className={styles.stack}>
            <TableWrap label={t(`files.states.${state}`)}>
              <table className={styles.table} data-testid={`files-${state}`}>
                <caption className={styles.visuallyHidden}>{t(`files.states.${state}`)}</caption>
                <thead>
                  <tr>
                    <th scope="col">{t('files.path')}</th>
                    <th scope="col">{t('files.library')}</th>
                    <th scope="col">{t('files.size')}</th>
                    <th scope="col">{t('files.detail')}</th>
                  </tr>
                </thead>
                <tbody>
                  {page.items.map((file) => (
                    <tr key={file.id}>
                      <td>
                        {file.publicationId === null ? (
                          <code>{file.relativePath}</code>
                        ) : (
                          <Link to={`/publications/${String(file.publicationId)}`}>
                            <code>{file.relativePath}</code>
                          </Link>
                        )}
                      </td>
                      <td>{file.libraryName}</td>
                      <td>{formatBytes(file.length)}</td>
                      <td>
                        {file.missingSince === null
                          ? null
                          : t('files.missingSince', { date: formatDateTime(file.missingSince) })}
                        {file.scanError ?? null}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </TableWrap>
            <Pager total={page.total} skip={page.skip} take={page.take} onChange={setSkip} />
          </div>
        )
      }
    </QueryState>
  );
}

export function FilesPanel(): ReactNode {
  const { t } = useTranslation();
  const [state, setState] = useState<FileState>('missing');
  return (
    <div className={styles.stack}>
      <div className={styles.tabs} role="group" aria-label={t('files.filter')}>
        {STATES.map((item) => (
          <button
            key={item}
            type="button"
            className={styles.tab}
            aria-pressed={state === item}
            onClick={() => {
              setState(item);
            }}
          >
            {t(`files.states.${item}`)}
          </button>
        ))}
      </div>
      <p className={styles.muted}>{t(`files.descriptions.${state}`)}</p>
      <FileTable key={state} state={state} />
    </div>
  );
}
