import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';
import styles from '../styles/ui.module.css';
import { Icon } from './Icon';

function errorText(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    const details = [error.detail, ...error.errors].filter(
      (value): value is string => typeof value === 'string' && value.length > 0,
    );
    return details.length > 0 ? details.join(' ') : fallback;
  }
  return fallback;
}

interface ErrorMessageProps {
  error: unknown;
  message?: string;
  onRetry?: () => void;
}

export function ErrorMessage({ error, message, onRetry }: ErrorMessageProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.error} role="alert">
      <div className={styles.stack}>
        <p>{message ?? errorText(error, t('errors.generic'))}</p>
        {onRetry === undefined ? null : (
          <div>
            <button type="button" className={styles.button} onClick={onRetry}>
              <Icon name="retry" size={18} />
              {t('common.retry')}
            </button>
          </div>
        )}
      </div>
    </div>
  );
}

export function Loading({ lines = 3 }: { lines?: number }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack} role="status" data-testid="loading">
      <span className={styles.visuallyHidden}>{t('common.loading')}</span>
      {Array.from({ length: lines }, (_value, index) => (
        <div key={index} className={styles.skeleton} />
      ))}
    </div>
  );
}

interface QueryLike<T> {
  data: T | undefined;
  error: unknown;
  isPending: boolean;
  refetch: () => unknown;
}

interface QueryStateProps<T> {
  query: QueryLike<T>;
  lines?: number;
  children: (data: T) => ReactNode;
}

export function QueryState<T>({ query, lines, children }: QueryStateProps<T>): ReactNode {
  if (query.data !== undefined) {
    return children(query.data);
  }
  if (query.isPending) {
    return <Loading lines={lines ?? 3} />;
  }
  return (
    <ErrorMessage
      error={query.error}
      onRetry={() => {
        void query.refetch();
      }}
    />
  );
}

const TONES = {
  neutral: styles.muted,
  success: styles.statusSuccess,
  danger: styles.statusDanger,
};

export function Status({
  message,
  tone = 'neutral',
}: {
  message: string | null;
  tone?: keyof typeof TONES;
}): ReactNode {
  return (
    <p role="status" className={TONES[tone]}>
      {message}
    </p>
  );
}
