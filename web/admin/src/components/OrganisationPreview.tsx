import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useOrganisationPreview } from '../api/organisation';
import type { LibraryRequest } from '../api/types';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';
import { QueryState } from './Feedback';
import { formatNumber } from './format';
import { TableWrap } from './TableWrap';

export function OrganisationPreview({
  libraryId,
  draft,
}: {
  libraryId: number;
  draft: LibraryRequest;
}): ReactNode {
  const { t } = useTranslation();
  const debounced = useDebounced(draft);
  const preview = useOrganisationPreview(libraryId, debounced);
  return (
    <div aria-live="polite" data-testid="organisation-preview">
      <QueryState query={preview}>
        {(data) => (
          <div className={styles.stack}>
            <p>
              {t('organisation.previewSummary', {
                publications: formatNumber(data.publications),
                changed: formatNumber(data.changed),
              })}
            </p>
            {data.folders.length === 0 ? null : (
              <TableWrap label={t('organisation.foldersCaption')}>
                <table className={styles.table}>
                  <caption className={styles.visuallyHidden}>
                    {t('organisation.foldersCaption')}
                  </caption>
                  <thead>
                    <tr>
                      <th scope="col">{t('organisation.folder')}</th>
                      <th scope="col">{t('organisation.count')}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.folders.map((folder) => (
                      <tr key={folder.path}>
                        <td>
                          <code>{folder.path === '' ? '/' : folder.path}</code>
                        </td>
                        <td>{formatNumber(folder.count)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </TableWrap>
            )}
            {data.truncated ? (
              <p className={styles.hint}>
                {t('organisation.previewTruncated', {
                  shown: formatNumber(data.folders.length),
                  total: formatNumber(data.folderCount),
                })}
              </p>
            ) : null}
          </div>
        )}
      </QueryState>
    </div>
  );
}
