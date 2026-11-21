import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Paged } from '../components/Pager';
import { useImportAction, useImportBatch, useImports } from '../api/organisation';
import type { ImportBatch, LibrarySummary } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import styles from '../styles/ui.module.css';
import { TableWrap } from '../components/TableWrap';
import { Icon } from '../components/Icon';

type Pending =
  { kind: 'confirm'; batch: ImportBatch } | { kind: 'undo'; batch: ImportBatch } | null;

function BatchTable({ batch }: { batch: ImportBatch }): ReactNode {
  const { t } = useTranslation();
  if (batch.items.length === 0) {
    return <p className={styles.muted}>{t('imports.nothing')}</p>;
  }
  return (
    <Paged items={batch.items} take={25}>
      {(visible) => (
        <TableWrap label={t('imports.itemsCaption')}>
          <table className={styles.table}>
            <caption className={styles.visuallyHidden}>{t('imports.itemsCaption')}</caption>
            <thead>
              <tr>
                <th scope="col">{t('imports.source')}</th>
                <th scope="col">{t('imports.target')}</th>
                <th scope="col">{t('imports.state')}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((item) => (
                <tr key={item.index}>
                  <td>
                    <code>{item.source}</code>
                  </td>
                  <td>
                    <code>{item.target ?? item.detail ?? ''}</code>
                  </td>
                  <td>{t(`imports.itemStates.${item.state}`, { defaultValue: item.state })}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableWrap>
      )}
    </Paged>
  );
}

function BatchItems({ batch }: { batch: ImportBatch }): ReactNode {
  const { t } = useTranslation();
  const [open, setOpen] = useState(batch.state === 'Previewed');
  const detail = useImportBatch(batch, open);
  return (
    <details
      open={open}
      onToggle={(event) => {
        setOpen(event.currentTarget.open);
      }}
    >
      <summary className={styles.summary}>{t('imports.showFiles')}</summary>
      {open ? (
        <QueryState query={detail}>{(data) => <BatchTable batch={data} />}</QueryState>
      ) : null}
    </details>
  );
}

function Batch({
  batch,
  onAction,
}: {
  batch: ImportBatch;
  onAction: (pending: Pending) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <li className={styles.card} data-testid="import-batch">
      <div className={styles.cardHeader}>
        <h3>{formatDateTime(batch.createdAt)}</h3>
        <span className={styles.badge}>
          {t(`imports.states.${batch.state}`, { defaultValue: batch.state })}
        </span>
      </div>
      <p className={styles.muted}>
        {t('imports.summary', {
          planned: batch.planned,
          moved: batch.moved,
          skipped: batch.skipped,
          failed: batch.failed,
        })}
      </p>
      <BatchItems batch={batch} />
      <div className={styles.row}>
        {batch.state === 'Previewed' && batch.planned > 0 ? (
          <button
            type="button"
            className={styles.primary}
            onClick={() => {
              onAction({ kind: 'confirm', batch });
            }}
          >
            <Icon name="check" size={18} />
            {t('imports.confirm')}
          </button>
        ) : null}
        {batch.state === 'Completed' ||
        batch.state === 'Interrupted' ||
        batch.state === 'UndoInterrupted' ? (
          <button
            type="button"
            className={styles.button}
            onClick={() => {
              onAction({ kind: 'undo', batch });
            }}
          >
            <Icon name="retry" size={18} />
            {t('imports.undo')}
          </button>
        ) : null}
      </div>
    </li>
  );
}

export function ImportsPanel({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  const imports = useImports(library.id);
  const action = useImportAction(library.id);
  const [pending, setPending] = useState<Pending>(null);
  if (library.mode === 'Filesystem') {
    return <p className={styles.muted}>{t('imports.filesystemOnly')}</p>;
  }
  const run = (): void => {
    if (pending === null) {
      return;
    }
    const request =
      pending.kind === 'confirm'
        ? {
            kind: 'confirm' as const,
            batchId: pending.batch.batchId,
            fingerprint: pending.batch.fingerprint,
          }
        : { kind: 'undo' as const, batchId: pending.batch.batchId };
    action.mutate(request, {
      onSettled: () => {
        setPending(null);
      },
    });
  };
  return (
    <div className={styles.stack}>
      <p className={styles.muted}>{t('imports.description', { folder: library.incoming ?? '' })}</p>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <div>
        <button
          type="button"
          className={styles.primary}
          disabled={action.isPending}
          onClick={() => {
            action.mutate({ kind: 'plan' });
          }}
        >
          {t('imports.plan')}
        </button>
      </div>
      <QueryState query={imports}>
        {(batches) =>
          batches.length === 0 ? (
            <p className={styles.muted}>{t('imports.none')}</p>
          ) : (
            <Paged
              items={[...batches].sort((a, b) => b.createdAt.localeCompare(a.createdAt))}
              take={10}
            >
              {(visible) => (
                <ul className={styles.list}>
                  {visible.map((batch) => (
                    <Batch key={batch.batchId} batch={batch} onAction={setPending} />
                  ))}
                </ul>
              )}
            </Paged>
          )
        }
      </QueryState>
      <ConfirmDialog
        open={pending !== null}
        busy={action.isPending}
        destructive={pending?.kind === 'undo'}
        title={pending?.kind === 'undo' ? t('imports.undoTitle') : t('imports.confirmTitle')}
        message={
          pending?.kind === 'undo'
            ? t('imports.undoMessage', { count: pending.batch.moved })
            : t('imports.confirmMessage', { count: pending?.batch.planned ?? 0 })
        }
        confirmLabel={pending?.kind === 'undo' ? t('imports.undo') : t('imports.confirm')}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={run}
      />
    </div>
  );
}
