import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { MetadataSettings } from '../api/metadata';
import { useUpdateMetadataSettings } from '../api/metadata';
import styles from '../styles/ui.module.css';
import { Icon } from './Icon';
import local from './ProviderPriority.module.css';

export function moved(order: readonly string[], from: number, to: number): string[] {
  const next = [...order];
  const [item] = next.splice(from, 1);
  if (item !== undefined) {
    next.splice(to, 0, item);
  }
  return next;
}

export function ProviderPriority({ settings }: { settings: MetadataSettings }): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateMetadataSettings();
  const names = new Map(settings.providers.map((provider) => [provider.id, provider.name]));
  const order = settings.priority.filter((id) => names.has(id));
  const move = (from: number, to: number): void => {
    update.mutate({ priority: moved(order, from, to) });
  };
  return (
    <fieldset className={styles.fieldset}>
      <legend className={styles.label}>{t('suggestions.settings.priority')}</legend>
      <p className={styles.hint}>{t('suggestions.settings.priorityHint')}</p>
      <ol className={local.list}>
        {order.map((id, index) => {
          const name = names.get(id) ?? id;
          return (
            <li key={id} className={local.item}>
              <span className={local.position}>{index + 1}</span>
              <span className={local.name}>{name}</span>
              <button
                type="button"
                className={styles.ghost}
                disabled={update.isPending || index === 0}
                aria-label={t('suggestions.settings.moveUp', { name })}
                onClick={() => {
                  move(index, index - 1);
                }}
              >
                <Icon name="sort-ascending" size={18} />
              </button>
              <button
                type="button"
                className={styles.ghost}
                disabled={update.isPending || index === order.length - 1}
                aria-label={t('suggestions.settings.moveDown', { name })}
                onClick={() => {
                  move(index, index + 1);
                }}
              >
                <Icon name="sort-descending" size={18} />
              </button>
            </li>
          );
        })}
      </ol>
      {settings.priorityCustomised ? (
        <div>
          <button
            type="button"
            className={styles.button}
            disabled={update.isPending}
            onClick={() => {
              update.mutate({ priority: [] });
            }}
          >
            {t('suggestions.settings.priorityReset')}
          </button>
        </div>
      ) : null}
    </fieldset>
  );
}
