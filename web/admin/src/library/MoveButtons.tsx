import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './collections.module.css';

/** Up and down buttons for moving one row of an ordered list. */
export function MoveButtons({
  name,
  index,
  count,
  onMove,
}: {
  name: string;
  index: number;
  count: number;
  onMove: (from: number, to: number) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <span className={styles.arrangeButtons}>
      <button
        type="button"
        className={ui.ghost}
        disabled={index === 0}
        aria-label={t('library.arrange.up', { name })}
        onClick={() => {
          onMove(index, index - 1);
        }}
      >
        <Icon name="sort-ascending" size={18} />
      </button>
      <button
        type="button"
        className={ui.ghost}
        disabled={index === count - 1}
        aria-label={t('library.arrange.down', { name })}
        onClick={() => {
          onMove(index, index + 1);
        }}
      >
        <Icon name="sort-descending" size={18} />
      </button>
    </span>
  );
}
