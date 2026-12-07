import type { ReactNode } from 'react';
import styles from './BookLoader.module.css';

const PAGES = [styles.page1, styles.page2, styles.page3, styles.page4, styles.page5];

interface BookLoaderProps {
  label: string;
  compact?: boolean;
}

export function BookLoader({ label, compact = false }: BookLoaderProps): ReactNode {
  return (
    <div className={compact ? styles.compact : styles.loader} role="status" data-testid="loading">
      <svg className={styles.book} viewBox="-2 -2 104 64" aria-hidden="true" focusable="false">
        <line x1="61" y1="50" x2="100" y2="50" />
        <line x1="0" y1="50" x2="39" y2="50" />
        {PAGES.map((page, index) => (
          <line
            key={index}
            className={`${styles.page ?? ''} ${page ?? ''}`}
            x1="61"
            y1="50"
            x2="100"
            y2="50"
          />
        ))}
        <path d="M42 50 V55 A3 3 0 0 0 45 58 H55 A3 3 0 0 0 58 55 V50" />
      </svg>
      <span>{label}</span>
    </div>
  );
}
