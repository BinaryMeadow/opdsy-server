import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useLogRetention, useSetLogRetention } from '../api/operations';
import type { LogRetentionStatus } from '../api/types';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { formatNumber } from '../components/format';
import styles from '../styles/ui.module.css';
import { LOG_SIZE_PRESETS, withCurrent } from './logRetention';

function LogRetentionForm({ status }: { status: LogRetentionStatus }): ReactNode {
  const { t } = useTranslation();
  const save = useSetLogRetention();
  const format = (count: number): string =>
    t('logs.retention.messages', {
      count,
      formatted: formatNumber(count),
    });
  return (
    <div className={styles.stack} data-testid="log-retention">
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      <Field label={t('logs.retention.label')} hint={t('logs.retention.hint')}>
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            value={status.capacity === null ? '' : String(status.capacity)}
            disabled={save.isPending}
            onChange={(event) => {
              save.mutate(event.target.value === '' ? null : Number(event.target.value));
            }}
          >
            <option value="">
              {t('logs.retention.default', { label: format(status.defaultCapacity) })}
            </option>
            {withCurrent(LOG_SIZE_PRESETS, status.capacity).map((count) => (
              <option key={count} value={String(count)}>
                {format(count)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Status tone="success" message={save.isSuccess ? t('logs.retention.saved') : null} />
    </div>
  );
}

export function LogRetentionSetting(): ReactNode {
  const status = useLogRetention();
  return (
    <QueryState query={status} lines={1}>
      {(data) => <LogRetentionForm status={data} />}
    </QueryState>
  );
}
