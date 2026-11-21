import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import { Icon } from './Icon';

interface PagerProps {
  total: number;
  skip: number;
  take: number;
  onChange: (skip: number) => void;
}

export function Pager({ total, skip, take, onChange }: PagerProps): ReactNode {
  const { t } = useTranslation();
  if (total <= take) {
    return null;
  }
  const page = Math.floor(skip / take) + 1;
  const pages = Math.max(1, Math.ceil(total / take));
  const jumps = pages > 2;
  return (
    <nav className={styles.row} aria-label={t('pager.label')}>
      {jumps ? (
        <button
          type="button"
          className={styles.button}
          disabled={page <= 1}
          onClick={() => {
            onChange(0);
          }}
        >
          <Icon name="skip-back" size={18} className={styles.flip} />
          {t('pager.first')}
        </button>
      ) : null}
      <button
        type="button"
        className={styles.button}
        disabled={page <= 1}
        onClick={() => {
          onChange(Math.max(0, skip - take));
        }}
      >
        <Icon name="arrow-left" size={18} className={styles.flip} />
        {t('pager.previous')}
      </button>
      <span className={styles.muted}>{t('pager.position', { page, pages })}</span>
      <button
        type="button"
        className={styles.button}
        disabled={page >= pages}
        onClick={() => {
          onChange(skip + take);
        }}
      >
        {t('pager.next')}
        <Icon name="arrow-right" size={18} className={styles.flip} />
      </button>
      {jumps ? (
        <button
          type="button"
          className={styles.button}
          disabled={page >= pages}
          onClick={() => {
            onChange((pages - 1) * take);
          }}
        >
          {t('pager.last')}
          <Icon name="skip-forward" size={18} className={styles.flip} />
        </button>
      ) : null}
    </nav>
  );
}

interface PagedProps<T> {
  items: readonly T[];
  take: number;
  children: (visible: readonly T[]) => ReactNode;
}

export function Paged<T>({ items, take, children }: PagedProps<T>): ReactNode {
  const [requested, setRequested] = useState(0);
  const last = items.length === 0 ? 0 : Math.floor((items.length - 1) / take) * take;
  const skip = Math.min(requested, last);
  if (items.length <= take) {
    return children(items);
  }
  return (
    <div className={styles.stack}>
      {children(items.slice(skip, skip + take))}
      <Pager total={items.length} skip={skip} take={take} onChange={setRequested} />
    </div>
  );
}
