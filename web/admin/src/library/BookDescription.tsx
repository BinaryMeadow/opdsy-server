import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { plainText } from '../components/format';
import styles from './book.module.css';

export const COLLAPSE_LENGTH = 600;

export function BookDescription({ html }: { html: string | null }): ReactNode {
  const { t } = useTranslation();
  const id = useId();
  const [expanded, setExpanded] = useState(false);
  const paragraphs = plainText(html);
  if (paragraphs.length === 0) {
    return null;
  }
  const long = paragraphs.join(' ').length > COLLAPSE_LENGTH;
  const collapsed = long && !expanded;
  return (
    <div className={styles.descriptionBlock}>
      <div id={id} className={collapsed ? styles.collapsed : undefined}>
        {paragraphs.map((paragraph, index) => (
          <p key={index} className={styles.description}>
            {paragraph}
          </p>
        ))}
      </div>
      {long ? (
        <button
          type="button"
          className={styles.readMore}
          aria-expanded={expanded}
          aria-controls={id}
          onClick={() => {
            setExpanded(!expanded);
          }}
        >
          {t(expanded ? 'library.book.readLess' : 'library.book.readMore')}
        </button>
      ) : null}
    </div>
  );
}
