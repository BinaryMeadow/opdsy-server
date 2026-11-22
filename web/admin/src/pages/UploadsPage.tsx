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
import { IncomingCard } from './IncomingCard';
import { UploadList } from './UploadList';
import type { LibrarySummary } from '../api/types';
import type { QueueItem } from './uploadQueue';
import { acceptedExtensions } from './uploadQueue';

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

function Uploader({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const libraryId = library.id;
  const queue = useUploadQueue(libraryId);
  const busy = queue.items.some((item) => item.state === 'uploading' || item.state === 'waiting');
  return (
    <>
      <DropZone
        busy={busy}
        accept={acceptedExtensions(library)}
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
              <Link className={styles.button} to={`/publications?library=${String(libraryId)}`}>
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
          if (all.length === 0) {
            return (
              <EmptyState
                icon="upload"
                title={t('uploads.noLibrariesTitle')}
                message={t('uploads.noLibrariesMessage')}
                action={
                  <Link className={styles.primary} to="/libraries/new">
                    {t('uploads.addLibrary')}
                  </Link>
                }
              />
            );
          }
          const library = all.find((item) => item.id === selected) ?? all[0];
          return (
            <>
              <Card title={t('uploads.target')} icon="library">
                <p className={styles.muted}>{t('uploads.targetHint')}</p>
                <LibraryPicker libraries={all} value={library?.id ?? null} onChange={setSelected} />
              </Card>
              {library === undefined ? null : (
                <>
                  <Uploader key={library.id} library={library} />
                  <IncomingCard key={`incoming-${String(library.id)}`} library={library} />
                </>
              )}
            </>
          );
        }}
      </QueryState>
    </Page>
  );
}
