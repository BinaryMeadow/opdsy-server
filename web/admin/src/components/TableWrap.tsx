import type { ReactNode } from 'react';
import styles from '../styles/ui.module.css';

export function TableWrap({ label, children }: { label: string; children: ReactNode }): ReactNode {
  return (
    <div className={styles.tableWrap} role="region" aria-label={label} tabIndex={0}>
      {children}
    </div>
  );
}
