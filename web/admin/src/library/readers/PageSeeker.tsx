import type { ReactNode } from 'react';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { publicationPath } from '../api';
import styles from './reader.module.css';

const THUMB_WIDTH = 160;

interface PageSeekerProps {
  publicationId: number;
  groups: readonly number[][];
  current: number;
  rtl: boolean;
  onSelect: (page: number) => void;
}

function cellLabel(group: readonly number[]): string {
  return group.map((page) => String(page + 1)).join('-');
}

export function PageSeeker({
  publicationId,
  groups,
  current,
  rtl,
  onSelect,
}: PageSeekerProps): ReactNode {
  const { t } = useTranslation();
  const active = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    active.current?.scrollIntoView({
      block: 'nearest',
      inline: 'center',
      behavior: still ? 'auto' : 'smooth',
    });
  }, [current, groups]);
  if (groups.length < 2) {
    return null;
  }
  return (
    <nav className={styles.seeker} aria-label={t('library.reader.seeker')}>
      <ol className={styles.seekerList} dir={rtl ? 'rtl' : 'ltr'}>
        {groups.map((group, index) => {
          const selected = index === current;
          const label = cellLabel(group);
          return (
            <li key={label}>
              <button
                ref={selected ? active : undefined}
                type="button"
                className={cx(styles.seekerCell, selected && styles.seekerActive)}
                aria-current={selected ? 'page' : undefined}
                aria-label={
                  group.length > 1
                    ? t('library.reader.seekerPages', { pages: label })
                    : t('library.reader.seekerPage', { page: label })
                }
                onClick={() => {
                  onSelect(group[0] ?? 0);
                }}
              >
                <span className={styles.seekerSheet}>
                  {group.map((page) => (
                    <img
                      key={page}
                      className={styles.seekerThumb}
                      src={publicationPath(
                        publicationId,
                        `/pages/${String(page)}?maxWidth=${String(THUMB_WIDTH)}`,
                      )}
                      alt=""
                      loading="lazy"
                      decoding="async"
                    />
                  ))}
                </span>
                <span className={styles.seekerNumber}>{label}</span>
              </button>
            </li>
          );
        })}
      </ol>
    </nav>
  );
}
