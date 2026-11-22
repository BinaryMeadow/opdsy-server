import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ErrorMessage } from '../../components/Feedback';
import styles from './reader.module.css';

export function ChapterError({ onRetry }: { onRetry: () => void }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.epubError}>
      <ErrorMessage error={null} message={t('library.reader.chapterFailed')} onRetry={onRetry} />
    </div>
  );
}

function isChapterDocument(element: HTMLIFrameElement): boolean {
  const doc = element.contentDocument;
  return doc !== null && /html|xml|svg/.test(doc.contentType);
}

export function useChapterLoad(source: string): {
  key: string;
  failed: boolean;
  loaded: (element: HTMLIFrameElement) => boolean;
  retry: () => void;
} {
  const [attempt, setAttempt] = useState(0);
  const [failedSource, setFailedSource] = useState<string | null>(null);
  return {
    key: `${source}|${String(attempt)}`,
    failed: failedSource === source,
    loaded: (element) => {
      const ok = isChapterDocument(element);
      setFailedSource(ok ? null : source);
      return ok;
    },
    retry: () => {
      setFailedSource(null);
      setAttempt((count) => count + 1);
    },
  };
}
