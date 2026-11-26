import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Paged } from '../components/Pager';
import { useHistory, useMetadataAction } from '../api/publications';
import type { MetadataOverride } from '../api/override';
import type { MetadataEdit } from '../api/types';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatDateTime, formatRating } from '../components/format';
import styles from '../styles/ui.module.css';
import { Icon } from '../components/Icon';

function summariseValue(key: string, value: unknown): string {
  if (Array.isArray(value)) {
    return value.join(', ');
  }
  if (key === 'rating' && typeof value === 'object' && value !== null && 'value' in value) {
    return formatRating(value as { value: number; count?: number | null });
  }
  return String(value);
}

function summarise(override: MetadataOverride | null): string {
  if (override === null) {
    return '';
  }
  return Object.entries(override)
    .filter(([, value]) => value !== null && value !== undefined)
    .map(([key, value]) => `${key}: ${summariseValue(key, value)}`)
    .join('; ');
}

export function HistoryPanel({ publicationId }: { publicationId: number }): ReactNode {
  const { t } = useTranslation();
  const history = useHistory(publicationId);
  const action = useMetadataAction(publicationId);
  const [target, setTarget] = useState<MetadataEdit | null>(null);
  return (
    <div className={styles.stack}>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <QueryState query={history}>
        {(items) =>
          items.length === 0 ? (
            <p className={styles.muted}>{t('history.none')}</p>
          ) : (
            <Paged items={items} take={10}>
              {(visible) => (
                <ol className={styles.list} data-testid="metadata-history">
                  {visible.map((item) => (
                    <li key={item.id} className={styles.card}>
                      <div className={styles.cardHeader}>
                        <h3>{t(`history.kinds.${item.kind}`, { defaultValue: item.kind })}</h3>
                        <span className={styles.caption}>
                          {t('history.by', {
                            date: formatDateTime(item.editedAt),
                            user: item.editedBy ?? t('history.system'),
                          })}
                        </span>
                      </div>
                      <p className={styles.muted}>
                        {summarise(item.override) || t('history.cleared')}
                      </p>
                      <div>
                        <button
                          type="button"
                          className={styles.button}
                          onClick={() => {
                            setTarget(item);
                          }}
                        >
                          <Icon name="retry" size={18} />
                          {t('history.rollback')}
                        </button>
                      </div>
                    </li>
                  ))}
                </ol>
              )}
            </Paged>
          )
        }
      </QueryState>
      <ConfirmDialog
        open={target !== null}
        busy={action.isPending}
        title={t('history.rollbackTitle')}
        message={t('history.rollbackMessage', {
          date: target === null ? '' : formatDateTime(target.editedAt),
        })}
        confirmLabel={t('history.rollback')}
        onCancel={() => {
          setTarget(null);
        }}
        onConfirm={() => {
          if (target !== null) {
            action.mutate(
              { kind: 'rollback', editId: target.id },
              {
                onSettled: () => {
                  setTarget(null);
                },
              },
            );
          }
        }}
      />
    </div>
  );
}
