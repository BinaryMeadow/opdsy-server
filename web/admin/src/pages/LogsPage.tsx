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
import { AuditRetentionSetting } from './AuditRetentionSetting';
import { LogRetentionSetting } from './LogRetentionSetting';
import logStyles from './LogsPage.module.css';

const LEVELS = ['Information', 'Warning', 'Error', 'Debug'] as const;

function levelClass(level: string): string | undefined {
  const value = level.toLowerCase();
  if (value === 'error' || value === 'fatal' || value === 'critical') {
    return styles.badgeDanger;
  }
  return value === 'warning' ? styles.badgeWarning : styles.badge;
}

interface EntryListProps<T> {
  items: readonly T[];
  label: string;
  testId: string;
  emptyMessage: string;
  renderEntry: (item: T) => ReactNode;
}

function EntryList<T extends { id: number | string }>({
  items,
  label,
  testId,
  emptyMessage,
  renderEntry,
}: EntryListProps<T>): ReactNode {
  if (items.length === 0) {
    return <p className={styles.muted}>{emptyMessage}</p>;
  }
  return (
    <Paged items={items} take={25}>
      {(visible) => (
        <ol className={logStyles.entries} aria-label={label} data-testid={testId}>
          {visible.map((item) => (
            <li key={item.id} className={logStyles.entry}>
              {renderEntry(item)}
            </li>
          ))}
        </ol>
      )}
    </Paged>
  );
}

function EntryHeader({
  timestamp,
  children,
}: {
  timestamp: string;
  children: ReactNode;
}): ReactNode {
  return (
    <div className={logStyles.entryHeader}>
      <time dateTime={timestamp} className={styles.caption}>
        {formatDateTime(timestamp)}
      </time>
      {children}
    </div>
  );
}

function LogTable({ items }: { items: readonly LogItem[] }): ReactNode {
  const { t } = useTranslation();
  return (
    <EntryList
      items={items}
      label={t('logs.server')}
      testId="log-table"
      emptyMessage={t('logs.none')}
      renderEntry={(item) => (
        <>
          <EntryHeader timestamp={item.timestamp}>
            <span className={levelClass(item.level)}>{item.level}</span>
          </EntryHeader>
          <p className={logStyles.message}>{item.message}</p>
          {item.category === null ? null : <span className={styles.caption}>{item.category}</span>}
          {item.exception === null ? null : (
            <pre className={logStyles.exception}>{item.exception}</pre>
          )}
        </>
      )}
    />
  );
}

function AuditTable({ items }: { items: readonly AuditItem[] }): ReactNode {
  const { t } = useTranslation();
  return (
    <EntryList
      items={items}
      label={t('audit.title')}
      testId="audit-table"
      emptyMessage={t('audit.none')}
      renderEntry={(item) => (
        <>
          <EntryHeader timestamp={item.occurredAt}>
            <span className={styles.badge}>{item.type}</span>
          </EntryHeader>
          <dl className={styles.definitions}>
            <dt>{t('audit.user')}</dt>
            <dd>{item.userName ?? ''}</dd>
            <dt>{t('audit.address')}</dt>
            <dd>{item.remoteAddress ?? ''}</dd>
          </dl>
          {item.detail === null ? null : <p className={logStyles.message}>{item.detail}</p>}
        </>
      )}
    />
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
        <p className={styles.muted}>{t('logs.storage')}</p>
        <div className={logStyles.filter}>
          <LogRetentionSetting />
        </div>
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
        <p className={styles.muted}>{t('audit.storage')}</p>
        <div className={logStyles.filter}>
          <AuditRetentionSetting />
        </div>
        <QueryState query={audit}>{(items) => <AuditTable items={items} />}</QueryState>
      </Card>
    </Page>
  );
}
