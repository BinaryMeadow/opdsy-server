import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ErrorMessage } from '../components/Feedback';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { useFavourite } from './api';
import styles from './bookActions.module.css';
import type { WebPublicationDetail } from './types';

const SPARKS = Array.from({ length: 10 }, (_, index) => index);

export function FavouriteButton({
  detail,
  className,
}: {
  detail: WebPublicationDetail;
  className?: string | undefined;
}): ReactNode {
  const { t } = useTranslation();
  const favourite = useFavourite(detail.card.id);
  const [toggles, setToggles] = useState(0);
  const pressed = favourite.isPending ? favourite.variables : detail.favourite;
  let animation: string | undefined;
  if (toggles > 0) {
    animation = pressed ? styles.pop : styles.unpop;
  }
  return (
    <>
      <button
        type="button"
        className={cx(className, styles.favourite)}
        aria-pressed={pressed}
        onClick={() => {
          if (favourite.isPending) {
            return;
          }
          setToggles((count) => count + 1);
          favourite.mutate(!detail.favourite);
        }}
      >
        <span key={toggles} className={cx(styles.heart, animation)}>
          <Icon name="heart" className={styles.heartIcon} />
          <span className={styles.burst} aria-hidden="true">
            {SPARKS.map((spark) => (
              <i key={spark} />
            ))}
          </span>
        </span>
        <span className={styles.label}>{t('library.book.favourite')}</span>
        <span className={styles.pip} aria-hidden="true" />
      </button>
      {favourite.isError ? <ErrorMessage error={favourite.error} /> : null}
    </>
  );
}
