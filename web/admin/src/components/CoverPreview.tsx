import type { ReactNode } from 'react';
import { useState } from 'react';
import styles from './CoverPreview.module.css';

interface CoverPreviewProps {
  src: string | null;
  alt: string;
  fallback: string;
}

export function CoverPreview({ src, alt, fallback }: CoverPreviewProps): ReactNode {
  const [failed, setFailed] = useState(false);
  if (src === null || failed) {
    return <span className={styles.fallback}>{fallback}</span>;
  }
  return (
    <img
      className={styles.cover}
      src={src}
      alt={alt}
      loading="lazy"
      onError={() => {
        setFailed(true);
      }}
    />
  );
}
