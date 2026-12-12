import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { To } from 'react-router';
import { Link } from 'react-router';
import type { IconName } from '../components/Icon';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import styles from './library.module.css';
import shelf from './shelf.module.css';
import type { WebCard } from './types';
import { Rating } from './Rating';
import { ReadBadge } from './ReadBadge';
import { useRail } from './useRail';

const KIND_BADGES: Record<string, BadgeKind> = {
  audiobook: 'audiobook',
  comic: 'comic',
  collection: 'collection',
};

type BadgeKind = 'book' | 'comic' | 'audiobook' | 'folder' | 'collection';

const BADGE_ICONS: Record<BadgeKind, IconName> = {
  book: 'book',
  comic: 'comic',
  audiobook: 'headphones',
  folder: 'folder',
  collection: 'collection',
};

function KindBadge({ kind }: { kind: string }): ReactNode {
  const { t } = useTranslation();
  const badge: BadgeKind = kind === 'folder' ? 'folder' : (KIND_BADGES[kind] ?? 'book');
  return (
    <span className={styles.kindBadge} role="img" aria-label={t(`library.badges.${badge}`)}>
      <Icon name={BADGE_ICONS[badge]} size={16} />
    </span>
  );
}

export function FavouriteBadge({ small = false }: { small?: boolean }): ReactNode {
  const { t } = useTranslation();
  return (
    <span
      className={small ? styles.favouriteChip : styles.favouriteBadge}
      role="img"
      aria-label={t('library.badges.favourite')}
    >
      <Icon name="heart-filled" size={small ? 13 : 15} />
    </span>
  );
}

export function authorNames(card: Pick<WebCard, 'authors'>): string {
  return card.authors.map((author) => author.name).join(', ');
}

interface CoverProps {
  card: WebCard;
  eager?: boolean;
}

export function Cover({ card, eager = false }: CoverProps): ReactNode {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);
  const percent = card.progress === null ? null : Math.round(card.progress.progression * 100);
  return (
    <div className={styles.cover}>
      {card.cover === null || failed ? (
        <div className={styles.placeholder} aria-hidden="true">
          <span className={styles.placeholderTitle}>{card.title}</span>
        </div>
      ) : (
        <img
          src={card.cover}
          alt=""
          loading={eager ? 'eager' : 'lazy'}
          decoding="async"
          onError={() => {
            setFailed(true);
          }}
        />
      )}
      <KindBadge kind={card.kind} />
      {card.favourite ? <FavouriteBadge /> : null}
      {card.progress?.finished === true ? (
        <span className={styles.badge}>{t('library.progress.finished')}</span>
      ) : null}
      {percent === null || card.progress?.finished === true ? null : (
        <progress
          className={styles.progress}
          max={100}
          value={percent}
          aria-label={t('library.progress.percent', { percent })}
        />
      )}
    </div>
  );
}

interface FolderCardProps {
  name: string;
  count: number;
  cover: string | null;
  favourite: boolean;
  read?: boolean | undefined;
  to: To;
}

function FolderCover({
  name,
  cover,
  favourite,
  read = false,
}: Omit<FolderCardProps, 'count' | 'to'>): ReactNode {
  const [failed, setFailed] = useState(false);
  return (
    <div className={styles.cover}>
      {cover === null || failed ? (
        <div className={styles.placeholder} aria-hidden="true">
          <span className={styles.placeholderTitle}>{name}</span>
        </div>
      ) : (
        <img
          src={cover}
          alt=""
          loading="lazy"
          decoding="async"
          onError={() => {
            setFailed(true);
          }}
        />
      )}
      <KindBadge kind="folder" />
      {favourite ? <FavouriteBadge /> : null}
      {read ? <ReadBadge /> : null}
    </div>
  );
}

export function FolderCard({
  name,
  count,
  cover,
  favourite,
  read = false,
  to,
}: FolderCardProps): ReactNode {
  const { t } = useTranslation();
  return (
    <article className={styles.card}>
      <Link
        to={to}
        className={styles.cardLink}
        aria-label={t('library.folders.open', { name, count })}
      >
        <FolderCover name={name} cover={cover} favourite={favourite} read={read} />
        <h3 className={styles.cardTitle}>{name}</h3>
      </Link>
      <p className={styles.cardMeta}>{t('library.browse.total', { count })}</p>
    </article>
  );
}

interface SelectProps {
  selected: boolean;
  onToggle: (id: number) => void;
}

interface BookCardProps {
  card: WebCard;
  select?: SelectProps | undefined;
  eager?: boolean;
  note?: string | undefined;
}

function BookCard({ card, select, eager = false, note }: BookCardProps): ReactNode {
  const { t } = useTranslation();
  const meta = card.series === null ? authorNames(card) : seriesLabel(card, t);
  return (
    <article className={styles.card}>
      {select === undefined ? null : (
        <input
          type="checkbox"
          className={styles.check}
          checked={select.selected}
          aria-label={t('library.bulk.selectOne', { title: card.title })}
          onChange={() => {
            select.onToggle(card.id);
          }}
        />
      )}
      <Link to={`/books/${String(card.id)}`} className={styles.cardLink}>
        <Cover card={card} eager={eager} />
        <h3 className={styles.cardTitle}>{card.title}</h3>
      </Link>
      {meta === '' ? null : <p className={styles.cardMeta}>{meta}</p>}
      {card.rating ? (
        <p className={styles.cardMeta}>
          <Rating rating={card.rating} compact />
        </p>
      ) : null}
      {note === undefined ? null : <p className={styles.cardNote}>{note}</p>}
    </article>
  );
}

function seriesLabel(card: WebCard, t: TFunction): string {
  const name = card.series?.name ?? '';
  return card.seriesPosition === null
    ? name
    : t('library.seriesPosition', { name, position: card.seriesPosition });
}

interface BookGridProps {
  cards: readonly WebCard[];
  selected?: ReadonlySet<number> | undefined;
  onToggle?: ((id: number) => void) | undefined;
}

export function BookGrid({ cards, selected, onToggle }: BookGridProps): ReactNode {
  return (
    <ul className={styles.grid}>
      {cards.map((card, index) => (
        <li key={card.id}>
          <BookCard
            card={card}
            eager={index < 12}
            select={
              selected === undefined || onToggle === undefined
                ? undefined
                : { selected: selected.has(card.id), onToggle }
            }
          />
        </li>
      ))}
    </ul>
  );
}

interface ShelfProps {
  title: string;
  to: string;
  total: number;
  cards: readonly WebCard[];
  leading?: readonly ReactNode[];
  notes?: ReadonlyMap<number, string>;
}

export function ShelfArrows({
  canBack,
  canForward,
  scroll,
}: Omit<ReturnType<typeof useRail>, 'ref'>): ReactNode {
  const { t } = useTranslation();
  if (!canBack && !canForward) {
    return null;
  }
  return (
    <div className={shelf.arrows}>
      <button
        type="button"
        className={shelf.arrow}
        aria-label={t('library.home.back')}
        disabled={!canBack}
        onClick={() => {
          scroll(-1);
        }}
      >
        <Icon name="chevron" size={18} className={shelf.back} />
      </button>
      <button
        type="button"
        className={shelf.arrow}
        aria-label={t('library.home.forward')}
        disabled={!canForward}
        onClick={() => {
          scroll(1);
        }}
      >
        <Icon name="chevron" size={18} className={ui.flip} />
      </button>
    </div>
  );
}

export function Shelf({ title, to, total, cards, leading = [], notes }: ShelfProps): ReactNode {
  const { t } = useTranslation();
  const { ref, ...arrows } = useRail(leading.length + cards.length);
  return (
    <section className={styles.shelf} aria-label={title}>
      <div className={styles.shelfHeader}>
        <h2>{title}</h2>
        <div className={shelf.tools}>
          {total > cards.length ? (
            <Link to={to} className={styles.seeAll}>
              {t('library.home.seeAll', { count: total })}
              <Icon name="chevron" size={16} className={ui.flip} />
            </Link>
          ) : null}
          <ShelfArrows {...arrows} />
        </div>
      </div>
      {leading.length + cards.length > 0 ? (
        <div ref={ref} className={styles.rail}>
          {leading}
          {cards.map((card, index) => (
            <BookCard key={card.id} card={card} eager={index < 6} note={notes?.get(card.id)} />
          ))}
        </div>
      ) : null}
    </section>
  );
}
