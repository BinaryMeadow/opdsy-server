import type { ReactNode } from 'react';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries } from '../api/libraries';
import { uploadFile } from '../api/uploads';
import { EmptyState } from '../components/EmptyState';
import { QueryState } from '../components/Feedback';
import { LibraryPicker } from '../components/LibraryPicker';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { DropZone } from './DropZone';
import { UploadList } from './UploadList';
import type { QueueItem } from './uploadQueue';
import { isManaged } from './uploadQueue';

function useUploadQueue(libraryId: number | null) {
  const [items, setItems] = useState<QueueItem[]>([]);
  const next = useRef(1);
  const patch = (id: number, change: Partial<QueueItem>): void => {
    setItems((current) => current.map((item) => (item.id === id ? { ...item, ...change } : item)));
  };
  const add = async (files: readonly File[]): Promise<void> => {
    if (libraryId === null || files.length === 0) {
      return;
    }
    const queued = files.map((file): QueueItem => ({
      id: next.current++,
      file,
      progress: 0,
      state: 'waiting',
      result: null,
      error: null,
    }));
    setItems((current) => [...queued, ...current]);
    for (const item of queued) {
      patch(item.id, { state: 'uploading' });
      try {
        const result = await uploadFile(libraryId, item.file, (progress) => {
          patch(item.id, { progress });
        });
        patch(item.id, { state: 'done', progress: 1, result: result.files[0] ?? null });
      } catch (error) {
        patch(item.id, { state: 'failed', error: error instanceof Error ? error.message : null });
      }
    }
  };
  return {
    items,
    add,
    clear: () => {
      setItems((current) =>
        current.filter((item) => item.state === 'uploading' || item.state === 'waiting'),
      );
    },
  };
}

function Uploader({ libraryId }: { libraryId: number }): ReactNode {
  const { t } = useTranslation();
  const queue = useUploadQueue(libraryId);
  const busy = queue.items.some((item) => item.state === 'uploading' || item.state === 'waiting');
  return (
    <>
      <DropZone
        busy={busy}
        onFiles={(files) => {
          void queue.add(files);
        }}
      />
      {queue.items.length === 0 ? null : (
        <Card
          title={t('uploads.results')}
          icon="list"
          actions={
            <>
              <Link className={styles.button} to={`/organisation?library=${String(libraryId)}`}>
                {t('uploads.review')}
              </Link>
              <button type="button" className={styles.ghost} disabled={busy} onClick={queue.clear}>
                {t('uploads.clear')}
              </button>
            </>
          }
        >
          <UploadList items={queue.items} />
        </Card>
      )}
    </>
  );
}

export function UploadsPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const [selected, setSelected] = useState<number | null>(null);
  return (
    <Page icon="upload" title={t('uploads.title')} description={t('uploads.description')}>
      <QueryState query={libraries}>
        {(all) => {
          const managed = all.filter(isManaged);
          if (managed.length === 0) {
            return (
              <EmptyState
                icon="upload"
                title={t('uploads.noManagedTitle')}
                message={t('uploads.noManagedMessage')}
                action={
                  <Link className={styles.primary} to="/organisation">
                    {t('uploads.setUpOrganisation')}
                  </Link>
                }
              />
            );
          }
          const libraryId = selected ?? managed[0]?.id ?? null;
          return (
            <>
              <Card title={t('uploads.target')} icon="library">
                <p className={styles.muted}>{t('uploads.targetHint')}</p>
                <LibraryPicker libraries={managed} value={libraryId} onChange={setSelected} />
              </Card>
              {libraryId === null ? null : <Uploader key={libraryId} libraryId={libraryId} />}
            </>
          );
        }}
      </QueryState>
    </Page>
  );
}
