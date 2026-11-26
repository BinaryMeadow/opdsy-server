import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { formatNumber } from '../components/format';
import ui from '../styles/ui.module.css';
import styles from './rating.module.css';
import type { WebRating } from './types';

interface RatingProps {
  rating: WebRating;
  compact?: boolean;
}

function useRatingText(rating: WebRating): { label: string; value: string } {
  const { t, i18n } = useTranslation();
  const value = new Intl.NumberFormat(i18n.language, {
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  }).format(rating.value);
  const base =
    rating.count === null
      ? t('library.rating.label', { value })
      : t('library.rating.labelCount', {
          value,
          count: rating.count,
          total: formatNumber(rating.count),
        });
  const label =
    rating.source === null
      ? base
      : t('library.rating.source', { rating: base, source: rating.source });
  return { label, value };
}

export function Rating({ rating, compact = false }: RatingProps): ReactNode {
  const { label, value } = useRatingText(rating);
  const fill = styles[`fill${String(Math.round(rating.value * 2))}`];
  return (
    <span className={compact ? styles.compact : styles.rating} title={label}>
      <span className={compact ? styles.stars : [styles.stars, fill].join(' ')} aria-hidden="true">
        {compact ? '★' : '★★★★★'}
      </span>
      <span aria-hidden="true">{value}</span>
      <span className={ui.visuallyHidden}>{label}</span>
    </span>
  );
}
