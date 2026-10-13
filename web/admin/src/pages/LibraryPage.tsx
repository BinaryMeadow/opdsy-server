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
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, Loading, Status } from '../components/Feedback';
import { emptyLibrary, LibraryBasics } from '../components/LibraryFields';
import { LibraryStatus } from '../components/LibraryStatus';
import { OpdsQr, OpdsUrls } from '../components/OpdsLinks';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { NotFoundPage } from './ErrorPage';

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
        <div className={styles.row}>
          <button
            type="submit"
            className={styles.primary}
            disabled={save.isPending || draft.name.trim() === ''}
          >
            {library === null ? t('libraries.create') : t('common.save')}
          </button>
          <Status message={save.isSuccess && library !== null ? t('common.saved') : null} />
        </div>
      )}
    </form>
  );
}

function DeleteLibrary({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const remove = useDeleteLibrary();
  const [open, setOpen] = useState(false);
  return (
    <>
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <p className={styles.muted}>{t('library.deleteDescription')}</p>
      <div>
        <button
          type="button"
          className={styles.danger}
          onClick={() => {
            setOpen(true);
          }}
        >
          {t('library.delete')}
        </button>
      </div>
      <ConfirmDialog
        open={open}
        destructive
        busy={remove.isPending}
        title={t('library.deleteTitle', { name: library.name })}
        message={t('library.deleteMessage')}
        confirmLabel={t('library.delete')}
        onCancel={() => {
          setOpen(false);
        }}
        onConfirm={() => {
          remove.mutate(library.id, {
            onSuccess: () => {
              setOpen(false);
              void navigate('/libraries', { replace: true });
            },
            onError: () => {
              setOpen(false);
            },
          });
        }}
      />
    </>
  );
}

function ExistingLibrary({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const scan = useStartScan();
  return (
    <Page
      title={library.name}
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
            {t('scans.scanNow')}
          </button>
        </>
      }
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      <Card title={t('opds.title')}>
        <p className={styles.muted}>{t('opds.description')}</p>
        <div className={formStyles.split}>
          <OpdsUrls library={library} />
          <OpdsQr library={library} />
        </div>
      </Card>
      <Card title={t('library.settings')}>
        <SettingsForm key={library.id} library={library} />
        <p>
          <Link to={`/organisation?library=${String(library.id)}`}>
            {t('library.organisationLink')}
          </Link>
        </p>
      </Card>
      <Card title={t('access.title')}>
        <AccessEditor libraryId={library.id} />
      </Card>
      {library.editable ? (
        <Card title={t('library.dangerZone')}>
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
      <Page title={t('libraries.add')} description={t('libraries.addDescription')}>
        <Card title={t('library.settings')}>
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
