import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  countExpiredAuditEvents,
  useAuditRetention,
  useSetAuditRetention,
} from '../api/operations';
import type { AuditRetentionStatus } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { formatNumber } from '../components/format';
import styles from '../styles/ui.module.css';
import { AUDIT_AGE_PRESETS, withCurrent } from './logRetention';

interface Pending {
  days: number | null;
  count: number;
}

function AuditRetentionForm({ status }: { status: AuditRetentionStatus }): ReactNode {
  const { t } = useTranslation();
  const save = useSetAuditRetention();
  const [pending, setPending] = useState<Pending | null>(null);
  const [checking, setChecking] = useState(false);
  const [checkError, setCheckError] = useState<Error | null>(null);
  const label = (days: number): string => {
    const preset = AUDIT_AGE_PRESETS.find((item) => item.days === days);
    return preset === undefined ? t('audit.retention.days', { count: days }) : t(preset.key);
  };
  const apply = async (days: number | null): Promise<void> => {
    setCheckError(null);
    setChecking(true);
    try {
      const count = await countExpiredAuditEvents(days ?? status.defaultDays);
      if (count > 0) {
        setPending({ days, count });
      } else {
        save.mutate(days);
      }
    } catch (error) {
      setCheckError(error instanceof Error ? error : new Error(String(error)));
    } finally {
      setChecking(false);
    }
  };
  const presets = AUDIT_AGE_PRESETS.map((preset) => preset.days);
  return (
    <div className={styles.stack} data-testid="audit-retention">
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      {checkError === null ? null : <ErrorMessage error={checkError} />}
      <Field label={t('audit.retention.label')} hint={t('audit.retention.hint')}>
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            value={status.maxAgeDays === null ? '' : String(status.maxAgeDays)}
            disabled={save.isPending || checking}
            onChange={(event) => {
              void apply(event.target.value === '' ? null : Number(event.target.value));
            }}
          >
            <option value="">
              {t('audit.retention.default', {
                count: status.defaultDays,
                formatted: formatNumber(status.defaultDays),
              })}
            </option>
            {withCurrent(presets, status.maxAgeDays).map((days) => (
              <option key={days} value={String(days)}>
                {label(days)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Status tone="success" message={save.isSuccess ? t('audit.retention.saved') : null} />
      <ConfirmDialog
        open={pending !== null}
        title={t('audit.retention.confirmTitle', { count: pending?.count ?? 0 })}
        message={t('audit.retention.confirmMessage', { count: pending?.count ?? 0 })}
        confirmLabel={t('audit.retention.confirm')}
        destructive
        busy={save.isPending}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={() => {
          if (pending !== null) {
            save.mutate(pending.days);
          }
          setPending(null);
        }}
      />
    </div>
  );
}

export function AuditRetentionSetting(): ReactNode {
  const status = useAuditRetention();
  return (
    <QueryState query={status} lines={1}>
      {(data) => <AuditRetentionForm status={data} />}
    </QueryState>
  );
}
