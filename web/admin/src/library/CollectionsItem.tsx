import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './bookActions.module.css';
import type { WebPublicationDetail } from './types';

/** Dock button that opens the collection picker and shows how many collections hold the book. */
export function CollectionsItem({
  detail,
  open,
  onOpen,
}: {
  detail: WebPublicationDetail;
  open: boolean;
  onOpen: (anchor: HTMLElement) => void;
}): ReactNode {
  const { t } = useTranslation();
  const count = detail.collections.length;
  return (
    <button
      type="button"
      className={cx(styles.item, styles.collections)}
      aria-haspopup="dialog"
      aria-expanded={open}
      title={t('library.picker.tooltip')}
      onClick={(event) => {
        onOpen(event.currentTarget);
      }}
    >
      <span className={styles.badgeWrap}>
        <Icon name="collection" />
        {count > 0 ? (
          <span className={styles.badge} aria-hidden="true">
            {count}
          </span>
        ) : null}
      </span>
      <span className={styles.label}>{t('library.book.collections')}</span>
      {count > 0 ? (
        <span className={ui.visuallyHidden}>{t('library.picker.inCount', { count })}</span>
      ) : null}
    </button>
  );
}
