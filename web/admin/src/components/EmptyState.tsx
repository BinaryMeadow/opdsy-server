import type { ReactNode } from 'react';
import styles from '../styles/ui.module.css';
import type { IconName } from './Icon';
import { Icon } from './Icon';

interface EmptyStateProps {
  icon: IconName;
  title: string;
  message?: string;
  action?: ReactNode;
}

export function EmptyState({ icon, title, message, action }: EmptyStateProps): ReactNode {
  return (
    <div className={styles.empty}>
      <span className={styles.emptyIcon}>
        <Icon name={icon} size={32} strokeWidth={1.6} />
      </span>
      <p className={styles.emptyTitle}>{title}</p>
      {message === undefined ? null : <p className={styles.emptyMessage}>{message}</p>}
      {action === undefined ? null : <div className={styles.emptyAction}>{action}</div>}
    </div>
  );
}
