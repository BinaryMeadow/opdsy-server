import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useScans } from '../api/libraries';
import { useClearMissing, useFiles } from '../api/publications';
import type { FileListItem, FileState } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import { formatBytes, formatDateTime } from '../components/format';
import { Pager } from '../components/Pager';
import styles from '../styles/ui.module.css';
import { TableWrap } from '../components/TableWrap';

const STATES: readonly FileState[] = ['missing', 'unindexed', 'stale'];

interface FileRowProps {
  file: FileListItem;
  missing: boolean;
  busy: boolean;
  onClear: (id: number) => void;
}

function FileRow({ file, missing, busy, onClear }: FileRowProps): ReactNode {
  const { t } = useTranslation();
  return (
    <tr>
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
      {missing ? (
        <td>
          <button
            type="button"
            className={styles.ghost}
            disabled={busy}
            aria-label={t('files.clearNamed', { path: file.relativePath })}
            onClick={() => {
              onClear(file.id);
            }}
          >
            <Icon name="trash" size={16} />
            {t('files.clear')}
          </button>
        </td>
      ) : null}
    </tr>
  );
}

interface FileListProps {
  state: FileState;
  items: readonly FileListItem[];
  busy: boolean;
  onClear: (id: number) => void;
}

function FileList({ state, items, busy, onClear }: FileListProps): ReactNode {
  const { t } = useTranslation();
  const missing = state === 'missing';
  return (
    <TableWrap label={t(`files.states.${state}`)}>
      <table className={styles.table} data-testid={`files-${state}`}>
        <caption className={styles.visuallyHidden}>{t(`files.states.${state}`)}</caption>
        <thead>
          <tr>
            <th scope="col">{t('files.path')}</th>
            <th scope="col">{t('files.library')}</th>
            <th scope="col">{t('files.size')}</th>
            <th scope="col">{t('files.detail')}</th>
            {missing ? (
              <th scope="col">
                <span className={styles.visuallyHidden}>{t('files.actions')}</span>
              </th>
            ) : null}
          </tr>
        </thead>
        <tbody>
          {items.map((file) => (
            <FileRow key={file.id} file={file} missing={missing} busy={busy} onClear={onClear} />
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}

function useRunningScan(): string | null {
  const scans = useScans();
  const libraries = useLibraries();
  const running = scans.data?.running ?? null;
  if (running === null) {
    return null;
  }
  return libraries.data?.find((library) => library.id === running)?.name ?? String(running);
}

interface ClearAllProps {
  scanning: string | null;
  busy: boolean;
  onClick: () => void;
}

function ClearAll({ scanning, busy, onClick }: ClearAllProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack}>
      {scanning === null ? null : (
        <p id="files-scan-running" className={styles.muted} role="status">
          {t('files.scanRunning', { library: scanning })}
        </p>
      )}
      <div className={styles.row}>
        <button
          type="button"
          className={styles.button}
          disabled={busy || scanning !== null}
          aria-describedby={scanning === null ? undefined : 'files-scan-running'}
          onClick={onClick}
        >
          <Icon name="trash" size={16} />
          {t('files.clearAll')}
        </button>
      </div>
    </div>
  );
}

function FileTable({ state }: { state: FileState }): ReactNode {
  const { t } = useTranslation();
  const scanning = useRunningScan();
  const [skip, setSkip] = useState(0);
  const files = useFiles(state, skip);
  const clear = useClearMissing();
  const [confirming, setConfirming] = useState(false);
  const missing = state === 'missing';
  const blocked = clear.isPending || scanning !== null;
  return (
    <div className={styles.stack}>
      {clear.isError ? <ErrorMessage error={clear.error} /> : null}
      <Status tone="success" message={clear.isSuccess ? t('files.cleared') : null} />
      {missing && (files.data?.total ?? 0) > 0 ? (
        <ClearAll
          scanning={scanning}
          busy={clear.isPending}
          onClick={() => {
            setConfirming(true);
          }}
        />
      ) : null}
      <QueryState query={files}>
        {(page) =>
          page.items.length === 0 ? (
            <p className={styles.muted} data-testid={`files-${state}-empty`}>
              {t(`files.empty.${state}`)}
            </p>
          ) : (
            <div className={styles.stack}>
              <FileList
                state={state}
                items={page.items}
                busy={blocked}
                onClear={(id) => {
                  clear.mutate(id);
                }}
              />
              <Pager total={page.total} skip={page.skip} take={page.take} onChange={setSkip} />
            </div>
          )
        }
      </QueryState>
      <ConfirmDialog
        open={confirming}
        title={t('files.clearAllTitle')}
        message={t('files.clearAllMessage')}
        confirmLabel={t('files.clearAll')}
        destructive
        busy={clear.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          clear.mutate(null);
          setConfirming(false);
        }}
      />
    </div>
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
