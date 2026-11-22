import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import {
  toRequest,
  useDeleteLibrary,
  useLibraries,
  useSaveLibrary,
  useStartScan,
} from '../api/libraries';
import type { LibraryRequest, LibrarySummary } from '../api/types';
import { AccessEditor } from '../components/AccessEditor';
import { DeleteSection } from '../components/DeleteSection';
import { ErrorMessage, Loading, Status } from '../components/Feedback';
import { emptyLibrary, LibraryBasics } from '../components/LibraryFields';
import { LibraryStatus } from '../components/LibraryStatus';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { NotFoundPage } from './ErrorPage';
import { Icon } from '../components/Icon';

function SettingsActions({
  creating,
  busy,
  saved,
}: {
  creating: boolean;
  busy: boolean;
  saved: boolean;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.row}>
      <button type="submit" className={styles.primary} disabled={busy}>
        {creating ? t('libraries.create') : t('common.save')}
      </button>
      <Status tone="success" message={saved ? t('common.saved') : null} />
    </div>
  );
}

function SettingsForm({ library }: { library: LibrarySummary | null }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const save = useSaveLibrary();
  const [draft, setDraft] = useState<LibraryRequest>(
    library === null ? emptyLibrary() : toRequest(library),
  );
  const readOnly = library !== null && !library.editable;
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    save.mutate(
      { id: library?.id ?? null, request: draft },
      {
        onSuccess: (result) => {
          if (library === null) {
            void navigate(`/libraries/${String(result.id)}`, { replace: true });
          }
        },
      },
    );
  };
  return (
    <form className={formStyles.narrowForm} onSubmit={submit} noValidate>
      {readOnly ? <p className={styles.notice}>{t('library.configuredElsewhere')}</p> : null}
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <LibraryBasics draft={draft} onChange={setDraft} disabled={readOnly} />
      {readOnly ? null : (
        <SettingsActions
          creating={library === null}
          busy={save.isPending || draft.name.trim() === ''}
          saved={save.isSuccess && library !== null}
        />
      )}
    </form>
  );
}

function DeleteLibrary({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const remove = useDeleteLibrary();
  return (
    <DeleteSection
      mutation={remove}
      target={library.id}
      description={t('library.deleteDescription')}
      label={t('library.delete')}
      title={t('library.deleteTitle', { name: library.name })}
      message={t('library.deleteMessage')}
      onDeleted={() => {
        void navigate('/libraries', { replace: true });
      }}
    />
  );
}

function ExistingLibrary({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const scan = useStartScan();
  return (
    <Page
      title={library.name}
      icon="library"
      description={library.rootPath}
      actions={
        <>
          <LibraryStatus library={library} />
          <button
            type="button"
            className={styles.primary}
            disabled={library.scanning || library.queued || scan.isPending}
            onClick={() => {
              scan.mutate(library.id);
            }}
          >
            <Icon name="sync" size={18} />
            {t('scans.scanNow')}
          </button>
        </>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <Card title={t('library.settings')} icon="settings">
        <SettingsForm key={library.id} library={library} />
        <p>
          <Link to={`/organisation?library=${String(library.id)}`}>
            {t('library.organisationLink')}
          </Link>
        </p>
      </Card>
      <Card title={t('access.title')} icon="shield">
        <AccessEditor libraryId={library.id} />
      </Card>
      {library.editable ? (
        <Card title={t('library.dangerZone')} icon="warning">
          <DeleteLibrary library={library} />
        </Card>
      ) : null}
    </Page>
  );
}

export function LibraryPage(): ReactNode {
  const { t } = useTranslation();
  const params = useParams();
  const libraries = useLibraries();
  if (params.id === undefined) {
    return (
      <Page icon="plus" title={t('libraries.add')} description={t('libraries.addDescription')}>
        <Card title={t('library.settings')} icon="settings">
          <SettingsForm library={null} />
        </Card>
      </Page>
    );
  }
  if (libraries.isPending) {
    return <Loading />;
  }
  if (libraries.isError) {
    return <ErrorMessage error={libraries.error} />;
  }
  const library = libraries.data.find((item) => String(item.id) === params.id);
  return library === undefined ? <NotFoundPage /> : <ExistingLibrary library={library} />;
}
