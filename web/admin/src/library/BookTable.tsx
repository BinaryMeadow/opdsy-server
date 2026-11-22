import type { ReactNode } from 'react';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { formatDate } from '../components/format';
import { TableWrap } from '../components/TableWrap';
import ui from '../styles/ui.module.css';
import styles from './browse.module.css';
import { authorNames, Cover } from './Cards';
import { formatLabels } from './formats';
import type { WebCard } from './types';

interface BookTableProps {
  cards: readonly WebCard[];
  selected?: ReadonlySet<number> | undefined;
  onToggle?: ((id: number) => void) | undefined;
  onToggleAll?: ((ids: number[], select: boolean) => void) | undefined;
}

function progressText(card: WebCard, finished: string, language: string): string {
  if (card.progress === null) {
    return '';
  }
  return card.progress.finished
    ? finished
    : new Intl.NumberFormat(language, { style: 'percent', maximumFractionDigits: 0 }).format(
        card.progress.progression,
      );
}

export function BookTable({ cards, selected, onToggle, onToggleAll }: BookTableProps): ReactNode {
  const { t, i18n } = useTranslation();
  const selectable = selected !== undefined && onToggle !== undefined && onToggleAll !== undefined;
  const chosen = selectable ? cards.filter((card) => selected.has(card.id)).length : 0;
  const allSelected = cards.length > 0 && chosen === cards.length;
  const all = useRef<HTMLInputElement>(null);
  useEffect(() => {
    if (all.current !== null) {
      all.current.indeterminate = chosen > 0 && chosen < cards.length;
    }
  }, [chosen, cards.length, selectable]);
  return (
    <TableWrap label={t('library.table.label')}>
      <table className={ui.table}>
        <thead>
          <tr>
            {selectable ? (
              <th scope="col" className={styles.selectCell}>
                <input
                  ref={all}
                  type="checkbox"
                  checked={allSelected}
                  aria-label={t('library.bulk.selectPage')}
                  onChange={() => {
                    onToggleAll(
                      cards.map((card) => card.id),
                      !allSelected,
                    );
                  }}
                />
              </th>
            ) : null}
            <th scope="col">{t('library.table.title')}</th>
            <th scope="col">{t('library.table.authors')}</th>
            <th scope="col">{t('library.table.series')}</th>
            <th scope="col">{t('library.table.format')}</th>
            <th scope="col">{t('library.table.published')}</th>
            <th scope="col">{t('library.table.added')}</th>
            <th scope="col">{t('library.table.progress')}</th>
          </tr>
        </thead>
        <tbody>
          {cards.map((card) => (
            <tr key={card.id}>
              {selectable ? (
                <td className={styles.selectCell}>
                  <input
                    type="checkbox"
                    checked={selected.has(card.id)}
                    aria-label={t('library.bulk.selectOne', { title: card.title })}
                    onChange={() => {
                      onToggle(card.id);
                    }}
                  />
                </td>
              ) : null}
              <td>
                <span className={styles.titleCell}>
                  <span className={styles.thumb}>
                    <Cover card={card} />
                  </span>
                  <Link to={`/books/${String(card.id)}`}>{card.title}</Link>
                </span>
              </td>
              <td>{authorNames(card)}</td>
              <td>
                {card.series === null ? null : (
                  <Link to={`/series/${String(card.series.id)}`}>
                    {card.seriesPosition === null
                      ? card.series.name
                      : t('library.seriesPosition', {
                          name: card.series.name,
                          position: card.seriesPosition,
                        })}
                  </Link>
                )}
              </td>
              <td>{formatLabels(card.formats)}</td>
              <td className={styles.nowrap}>{card.published ?? ''}</td>
              <td className={styles.nowrap}>{formatDate(card.added)}</td>
              <td className={styles.nowrap}>
                {progressText(card, t('library.progress.finished'), i18n.language)}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}
