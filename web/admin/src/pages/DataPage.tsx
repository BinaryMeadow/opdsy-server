import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  backupPath,
  exportPath,
  useBackups,
  useCreateBackup,
  useDeleteBackup,
  useImport,
} from '../api/operations';
import type { BackupStatus, ImportSummary } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatBytes, formatDateTime, formatNumber } from '../components/format';
import { Card, Page } from '../components/Page';
import { TableWrap } from '../components/TableWrap';
import styles from '../styles/ui.module.css';
import { Icon } from '../components/Icon';

function BackupList({
  status,
  busy,
  onDelete,
}: {
  status: BackupStatus;
  busy: boolean;
  onDelete: (name: string) => void;
}): ReactNode {
  const { t } = useTranslation();
  if (status.backups.length === 0) {
    return <p className={styles.muted}>{t('data.backups.empty')}</p>;
  }
  return (
    <TableWrap label={t('data.backups.list')}>
      <table className={styles.table} data-testid="backup-list">
        <caption className={styles.visuallyHidden}>{t('data.backups.list')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('data.backups.name')}</th>
            <th scope="col">{t('data.backups.created')}</th>
            <th scope="col">{t('data.backups.size')}</th>
            <th scope="col">
              <span className={styles.visuallyHidden}>{t('data.backups.actions')}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {status.backups.map((backup) => (
            <tr key={backup.name}>
              <td>
                <code>{backup.name}</code>
              </td>
              <td>{formatDateTime(backup.createdAt)}</td>
              <td>{formatBytes(backup.length)}</td>
              <td>
                <a
                  className={styles.button}
                  href={backupPath(backup.name)}
                  download={backup.name}
                  aria-label={t('data.backups.downloadNamed', { name: backup.name })}
                >
                  <Icon name="download" size={18} />
                  {t('data.backups.download')}
                </a>
                <button
                  type="button"
                  className={styles.ghost}
                  disabled={busy}
                  aria-label={t('data.backups.deleteNamed', { name: backup.name })}
                  onClick={() => {
                    onDelete(backup.name);
                  }}
                >
                  <Icon name="trash" size={18} />
                  {t('data.backups.delete')}
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}

function BackupSchedule({ status }: { status: BackupStatus }): ReactNode {
  const { t } = useTranslation();
  return (
    <dl className={styles.definitions} data-testid="backup-schedule">
      <dt>{t('data.backups.schedule')}</dt>
      <dd>
        {status.enabled
          ? t('data.backups.every', { interval: status.interval })
          : t('data.backups.disabled')}
      </dd>
      <dt>{t('data.backups.retention')}</dt>
      <dd>{t('data.backups.retentionValue', { count: status.retention })}</dd>
      <dt>{t('data.backups.next')}</dt>
      <dd>
        {status.nextBackupAt === null
          ? t('data.backups.notScheduled')
          : formatDateTime(status.nextBackupAt)}
      </dd>
    </dl>
  );
}

function Backups(): ReactNode {
  const { t } = useTranslation();
  const backups = useBackups();
  const create = useCreateBackup();
  const remove = useDeleteBackup();
  const [pending, setPending] = useState<string | null>(null);
  return (
    <div className={styles.stack}>
      <p className={styles.muted}>{t('data.backups.description')}</p>
      {create.isError ? <ErrorMessage error={create.error} /> : null}
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <Status tone="success" message={remove.isSuccess ? t('data.backups.deleted') : null} />
      <div className={styles.row}>
        <button
          type="button"
          className={styles.primary}
          disabled={create.isPending}
          onClick={() => {
            create.mutate();
          }}
        >
          <Icon name="database" size={18} />
          {t('data.backups.create')}
        </button>
        <Status
          tone="success"
          message={
            create.isSuccess ? t('data.backups.createdNamed', { name: create.data.name }) : null
          }
        />
      </div>
      <QueryState query={backups}>
        {(status) => (
          <>
            <BackupSchedule status={status} />
            <BackupList status={status} busy={remove.isPending} onDelete={setPending} />
          </>
        )}
      </QueryState>
      <ConfirmDialog
        open={pending !== null}
        title={t('data.backups.deleteTitle')}
        message={t('data.backups.deleteMessage', { name: pending ?? '' })}
        confirmLabel={t('data.backups.delete')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={() => {
          if (pending !== null) {
            remove.mutate(pending);
          }
          setPending(null);
        }}
      />
    </div>
  );
}

function Export(): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack}>
      <p className={styles.muted}>{t('data.export.description')}</p>
      <div className={styles.row}>
        <a className={styles.primary} href={exportPath} download data-testid="export-link">
          <Icon name="download" size={18} />
          {t('data.export.download')}
        </a>
      </div>
    </div>
  );
}

function ImportResult({ summary }: { summary: ImportSummary }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack} data-testid="import-summary">
      <dl className={styles.definitions}>
        <dt>{t('data.import.users')}</dt>
        <dd>{formatNumber(summary.usersImported)}</dd>
        <dt>{t('data.import.usersSkipped')}</dt>
        <dd>
          {summary.usersSkipped.length === 0 ? formatNumber(0) : summary.usersSkipped.join(', ')}
        </dd>
        <dt>{t('data.import.libraries')}</dt>
        <dd>{formatNumber(summary.librariesImported)}</dd>
        <dt>{t('data.import.settings')}</dt>
        <dd>{formatNumber(summary.settingsImported)}</dd>
        <dt>{t('data.import.metadata')}</dt>
        <dd>{formatNumber(summary.metadataImported)}</dd>
        <dt>{t('data.import.progress')}</dt>
        <dd>{formatNumber(summary.progressImported)}</dd>
        <dt>{t('data.import.pending')}</dt>
        <dd>{formatNumber(summary.pending)}</dd>
      </dl>
      {summary.warnings.length > 0 ? (
        <ul className={styles.list} aria-label={t('data.import.warnings')}>
          {summary.warnings.map((warning) => (
            <li key={warning}>{warning}</li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

function Import(): ReactNode {
  const { t } = useTranslation();
  const inputId = useId();
  const action = useImport();
  const [file, setFile] = useState<File | null>(null);
  return (
    <form
      className={styles.stack}
      onSubmit={(event) => {
        event.preventDefault();
        if (file !== null) {
          action.mutate(file);
        }
      }}
    >
      <p className={styles.muted}>{t('data.import.description')}</p>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <div className={styles.field}>
        <label className={styles.label} htmlFor={inputId}>
          <Icon name="folder" size={18} />
          {t('data.import.choose')}
        </label>
        <input
          id={inputId}
          type="file"
          accept=".zip,application/zip"
          aria-describedby={`${inputId}-hint`}
          onChange={(event) => {
            setFile(event.target.files?.[0] ?? null);
          }}
        />
        <span id={`${inputId}-hint`} className={styles.hint}>
          {t('data.import.hint')}
        </span>
      </div>
      <div className={styles.row}>
        <button
          type="submit"
          className={styles.primary}
          disabled={file === null || action.isPending}
        >
          <Icon name="upload" size={18} />
          {t('data.import.run')}
        </button>
        <Status tone="success" message={action.isSuccess ? t('data.import.done') : null} />
      </div>
      {action.isSuccess ? <ImportResult summary={action.data} /> : null}
    </form>
  );
}

export function DataPage(): ReactNode {
  const { t } = useTranslation();
  return (
    <Page icon="database" title={t('data.title')} description={t('data.description')}>
      <Card title={t('data.backups.title')} icon="database">
        <Backups />
      </Card>
      <Card title={t('data.export.title')} icon="download">
        <Export />
      </Card>
      <Card title={t('data.import.title')} icon="upload">
        <Import />
      </Card>
    </Page>
  );
}
