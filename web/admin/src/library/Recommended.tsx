import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { usePreferences } from '../store/preferences';
import { useRecommendations } from './api';
import { Shelf } from './Cards';
import type { WebRecommendation } from './types';

function useReasonText(): (recommendation: WebRecommendation) => string {
  const { t } = useTranslation();
  return ({ reasons }) =>
    reasons
      .map((reason) => t(`library.recommendation.${reason.kind}`, { name: reason.name ?? '' }))
      .join(t('library.recommendation.separator'));
}

export function RecommendedShelf(): ReactNode {
  const { t } = useTranslation();
  const enabled = usePreferences((state) => state.recommendations);
  const query = useRecommendations(enabled);
  const reasonText = useReasonText();
  const items = query.data ?? [];
  if (!enabled || items.length === 0) {
    return null;
  }
  return (
    <Shelf
      title={t('library.home.recommended')}
      to="/browse?sort=rating"
      total={items.length}
      cards={items.map((item) => item.card)}
      notes={new Map(items.map((item) => [item.card.id, reasonText(item)]))}
    />
  );
}
