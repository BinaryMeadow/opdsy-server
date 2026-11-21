import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Paged } from '../components/Pager';
import { useLogs } from '../api/system';
import type { AuditItem, LogItem } from '../api/types';
import { useAudit } from '../api/users';
import { Field } from '../components/Field';
import { QueryState } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import logStyles from './LogsPage.module.css';

const LEVELS = ['Information', 'Warning', 'Error', 'Debug'] as const;

function levelClass(level: string): string | undefined {
  const value = level.toLowerCase();
  if (value === 'error' || value === 'fatal' || value === 'critical') {
    return styles.badgeDanger;
  }
  return value === 'warning' ? styles.badgeWarning : styles.badge;
}

function LogTable({ items }: { items: readonly LogItem[] }): ReactNode {
  const { t } = useTranslation();
  if (items.length === 0) {
    return <p className={styles.muted}>{t('logs.none')}</p>;
  }
  return (
    <Paged items={items} take={25}>
      {(visible) => (
        <ol className={logStyles.entries} aria-label={t('logs.server')} data-testid="log-table">
          {visible.map((item) => (
            <li key={item.id} className={logStyles.entry}>
              <div className={logStyles.entryHeader}>
                <time dateTime={item.timestamp} className={styles.caption}>
                  {formatDateTime(item.timestamp)}
                </time>
                <span className={levelClass(item.level)}>{item.level}</span>
              </div>
              <p className={logStyles.message}>{item.message}</p>
              {item.category === null ? null : (
                <span className={styles.caption}>{item.category}</span>
              )}
              {item.exception === null ? null : (
                <pre className={logStyles.exception}>{item.exception}</pre>
              )}
            </li>
          ))}
        </ol>
      )}
    </Paged>
  );
}

function AuditTable({ items }: { items: readonly AuditItem[] }): ReactNode {
  const { t } = useTranslation();
  if (items.length === 0) {
    return <p className={styles.muted}>{t('audit.none')}</p>;
  }
  return (
    <Paged items={items} take={25}>
      {(visible) => (
        <ol className={logStyles.entries} aria-label={t('audit.title')} data-testid="audit-table">
          {visible.map((item) => (
            <li key={item.id} className={logStyles.entry}>
              <div className={logStyles.entryHeader}>
                <time dateTime={item.occurredAt} className={styles.caption}>
                  {formatDateTime(item.occurredAt)}
                </time>
                <span className={styles.badge}>{item.type}</span>
              </div>
              <dl className={styles.definitions}>
                <dt>{t('audit.user')}</dt>
                <dd>{item.userName ?? ''}</dd>
                <dt>{t('audit.address')}</dt>
                <dd>{item.remoteAddress ?? ''}</dd>
              </dl>
              {item.detail === null ? null : <p className={logStyles.message}>{item.detail}</p>}
            </li>
          ))}
        </ol>
      )}
    </Paged>
  );
}

export function LogsPage(): ReactNode {
  const { t } = useTranslation();
  const [level, setLevel] = useState<string>('Information');
  const logs = useLogs(level);
  const audit = useAudit();
  return (
    <Page icon="logs" title={t('logs.title')} description={t('logs.description')}>
      <Card title={t('logs.server')} icon="server">
        <div className={logStyles.filter}>
          <Field label={t('logs.minimumLevel')}>
            {({ id, describedBy }) => (
              <select
                id={id}
                className={styles.input}
                aria-describedby={describedBy}
                value={level}
                onChange={(event) => {
                  setLevel(event.target.value);
                }}
              >
                {LEVELS.map((item) => (
                  <option key={item} value={item}>
                    {t(`logs.levels.${item}`)}
                  </option>
                ))}
              </select>
            )}
          </Field>
        </div>
        <QueryState query={logs}>{(items) => <LogTable items={items} />}</QueryState>
      </Card>
      <Card title={t('audit.title')} icon="activity">
        <QueryState query={audit}>{(items) => <AuditTable items={items} />}</QueryState>
      </Card>
    </Page>
  );
}
