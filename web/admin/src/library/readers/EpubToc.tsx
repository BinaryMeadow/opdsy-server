import type { ReactNode } from 'react';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import type { WebEpub } from '../types';
import { spineIndex } from './epubFrame';
import styles from './reader.module.css';

interface EpubTocProps {
  book: WebEpub;
  current: number;
  onChoose: (index: number, fragment: string | null) => void;
  onClose: () => void;
}

export function EpubToc({ book, current, onChoose, onClose }: EpubTocProps): ReactNode {
  const { t } = useTranslation();
  const panel = useRef<HTMLElement>(null);
  useEffect(() => {
    panel.current?.querySelector<HTMLElement>('[aria-current="true"], button')?.focus();
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        onClose();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
    };
  }, [onClose]);
  const entries =
    book.toc.length > 0
      ? book.toc
      : book.spine
          .filter((item) => item.linear)
          .map((item) => ({ label: item.href, href: item.href, depth: 0 }));
  const active = entries.reduce(
    (found, entry, index) =>
      spineIndex(book.spine, entry.href) <= current && spineIndex(book.spine, entry.href) >= 0
        ? index
        : found,
    -1,
  );
  return (
    <nav ref={panel} className={styles.toc} aria-label={t('library.reader.contents')}>
      <div className={styles.tocHeader}>
        <h2>{t('library.reader.contents')}</h2>
        <button
          type="button"
          className={styles.tool}
          aria-label={t('library.reader.closeContents')}
          onClick={onClose}
        >
          <Icon name="close" size={18} />
        </button>
      </div>
      <ol className={styles.tocList}>
        {entries.map((entry, index) => {
          const spine = spineIndex(book.spine, entry.href);
          return (
            <li key={`${entry.href}-${String(index)}`}>
              <button
                type="button"
                className={cx(styles.tocItem, index === active && styles.trackActive)}
                data-depth={Math.min(entry.depth, 3)}
                aria-current={index === active ? 'true' : undefined}
                disabled={spine < 0}
                onClick={() => {
                  const hash = entry.href.indexOf('#');
                  onChoose(spine, hash < 0 ? null : entry.href.slice(hash + 1));
                }}
              >
                {entry.label}
              </button>
            </li>
          );
        })}
      </ol>
    </nav>
  );
}
