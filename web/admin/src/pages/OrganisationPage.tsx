import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { toRequest, useLibraries, useSaveLibrary } from '../api/libraries';
import { useOrganisationPreview } from '../api/organisation';
import type { LibraryRequest, LibrarySummary } from '../api/types';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatNumber } from '../components/format';
import { OrganisationFields } from '../components/LibraryFields';
import { LibraryPicker } from '../components/LibraryPicker';
import { Card, Page } from '../components/Page';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';
import { ImportsPanel } from './ImportsPanel';
import { TableWrap } from '../components/TableWrap';
import { Icon } from '../components/Icon';

function Preview({ libraryId, draft }: { libraryId: number; draft: LibraryRequest }): ReactNode {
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

function Editor({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const save = useSaveLibrary();
  const [draft, setDraft] = useState<LibraryRequest>(toRequest(library));
  return (
    <>
      <Card title={t('organisation.settings')} icon="organisation">
        {library.editable ? null : (
          <p className={styles.notice}>{t('library.configuredElsewhere')}</p>
        )}
        <form
          className={styles.stack}
          onSubmit={(event) => {
            event.preventDefault();
            save.mutate({ id: library.id, request: draft });
          }}
        >
          {save.isError ? <ErrorMessage error={save.error} /> : null}
          <OrganisationFields draft={draft} onChange={setDraft} disabled={!library.editable} />
          {library.editable ? (
            <div className={styles.row}>
              <button type="submit" className={styles.primary} disabled={save.isPending}>
                <Icon name="check" size={18} />
                {t('organisation.save')}
              </button>
              <Status message={save.isSuccess ? t('organisation.saved') : null} />
            </div>
          ) : null}
        </form>
      </Card>
      <Card title={t('organisation.preview')} icon="eye">
        <p className={styles.muted}>{t('organisation.previewDescription')}</p>
        <Preview libraryId={library.id} draft={draft} />
      </Card>
      <Card title={t('imports.title')} icon="inbox">
        <ImportsPanel key={`${String(library.id)}-${library.mode}`} library={library} />
      </Card>
    </>
  );
}

export function OrganisationPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const [params, setParams] = useSearchParams();
  const requested = Number(params.get('library') ?? Number.NaN);
  return (
    <Page
      icon="organisation"
      title={t('organisation.title')}
      description={t('organisation.description')}
    >
      <QueryState query={libraries}>
        {(items) => {
          const library = items.find((item) => item.id === requested) ?? items[0];
          if (library === undefined) {
            return <p className={styles.muted}>{t('libraries.empty')}</p>;
          }
          return (
            <>
              <LibraryPicker
                libraries={items}
                value={library.id}
                onChange={(id) => {
                  setParams(id === null ? {} : { library: String(id) }, { replace: true });
                }}
              />
              <Editor key={library.id} library={library} />
            </>
          );
        }}
      </QueryState>
    </Page>
  );
}
