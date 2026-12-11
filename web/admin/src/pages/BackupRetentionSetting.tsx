import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useBackupRetention } from '../api/operations';
import type { BackupStatus } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import styles from '../styles/ui.module.css';
import { MAX_AGE_PRESETS, expiredBackups, maxAgeChoices } from './backupRetention';

export function BackupRetention({ status }: { status: BackupStatus }): ReactNode {
  const { t } = useTranslation();
  const save = useBackupRetention();
  const [pending, setPending] = useState<number | null>(null);
  const expiring = pending === null ? [] : expiredBackups(status.backups, pending);
  const label = (days: number): string => {
    const preset = MAX_AGE_PRESETS.find((item) => item.days === days);
    return preset === undefined ? t('data.backups.maxAge.days', { count: days }) : t(preset.key);
  };
  const apply = (days: number | null): void => {
    if (days !== null && expiredBackups(status.backups, days).length > 0) {
      setPending(days);
    } else {
      save.mutate(days);
    }
  };
  return (
    <div className={styles.stack} data-testid="backup-retention">
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <Field
        label={t('data.backups.maxAge.label')}
        hint={t('data.backups.maxAge.hint', { count: status.retention })}
      >
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            value={status.maxAgeDays === null ? '' : String(status.maxAgeDays)}
            disabled={save.isPending}
            onChange={(event) => {
              apply(event.target.value === '' ? null : Number(event.target.value));
            }}
          >
            <option value="">{t('data.backups.maxAge.off')}</option>
            {maxAgeChoices(status.maxAgeDays).map((days) => (
              <option key={days} value={String(days)}>
                {label(days)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Status tone="success" message={save.isSuccess ? t('data.backups.maxAge.saved') : null} />
      <ConfirmDialog
        open={pending !== null}
        title={t('data.backups.maxAge.confirmTitle', { count: expiring.length })}
        message={t('data.backups.maxAge.confirmMessage', { count: expiring.length })}
        confirmLabel={t('data.backups.maxAge.confirm')}
        destructive
        busy={save.isPending}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={() => {
          if (pending !== null) {
            save.mutate(pending);
          }
          setPending(null);
        }}
      />
    </div>
  );
}
