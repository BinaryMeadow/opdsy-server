import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './book.module.css';
import { Cover, ShelfArrows } from './Cards';
import shelf from './shelf.module.css';
import type { WebCard } from './types';
import { useRail } from './useRail';

function status(card: WebCard, current: boolean, t: TFunction): string {
  if (current) {
    return t('library.book.thisBook');
  }
  if (card.progress === null) {
    return t('library.book.notStarted');
  }
  return card.progress.finished
    ? t('library.progress.finished')
    : t('library.progress.percent', { percent: Math.round(card.progress.progression * 100) });
}

export function SeriesShelf({
  series,
  cards,
  current,
}: {
  series: NonNullable<WebCard['series']>;
  cards: readonly WebCard[];
  current: number;
}): ReactNode {
  const { t } = useTranslation();
  const { ref, ...arrows } = useRail(cards.length);
  const id = `series-${String(series.id)}`;
  return (
    <section className={styles.series} aria-labelledby={id}>
      <div className={styles.seriesHead}>
        <h2 id={id}>{t('library.book.moreInSeries', { name: series.name })}</h2>
        <div className={shelf.tools}>
          <ShelfArrows {...arrows} />
          <Link to={`/series/${String(series.id)}`} className={styles.viewSeries}>
            {t('library.book.viewSeries')}
            <Icon name="chevron" size={16} className={ui.flip} />
          </Link>
        </div>
      </div>
      <div ref={ref} className={styles.seriesRail}>
        <ol>
          {cards.map((card) => {
            const here = card.id === current;
            return (
              <li key={card.id}>
                <Link
                  to={`/books/${String(card.id)}`}
                  aria-current={here ? 'page' : undefined}
                  className={styles.seriesItem}
                >
                  {card.seriesPosition === null ? null : (
                    <span className={styles.seriesNumber}>
                      {t('library.book.seriesNumber', { position: card.seriesPosition })}
                    </span>
                  )}
                  <Cover card={card} />
                  <span className={styles.seriesTitle}>{card.title}</span>
                  <span className={styles.seriesStatus}>{status(card, here, t)}</span>
                </Link>
              </li>
            );
          })}
        </ol>
      </div>
    </section>
  );
}
