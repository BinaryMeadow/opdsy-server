import type { FocusEvent, PointerEvent, ReactNode, RefObject } from 'react';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ErrorMessage, Status } from '../components/Feedback';
import { cx } from '../components/format';
import { Icon, type IconName } from '../components/Icon';
import { useDisclosure } from '../hooks/useDisclosure';
import { useMarkProgress } from './api';
import styles from './bookActions.module.css';
import { DeleteBook } from './DeleteBook';
import { FavouriteButton } from './FavouriteButton';
import { FixMatch } from './FixMatch';
import { deviceId, toDocument } from './progression';
import type { WebPublicationDetail, WebReaders } from './types';

type ReaderKind = keyof WebReaders;

const READER_ORDER: ReaderKind[] = ['epub', 'pages', 'audio', 'pdf'];

const READER_ICONS: Record<ReaderKind, IconName> = {
  epub: 'book',
  pages: 'comic',
  audio: 'headphones',
  pdf: 'book',
};

const RING_RADIUS = 18;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

function useReaderLabels(): Record<ReaderKind, string> {
  const { t } = useTranslation();
  return {
    epub: t('library.book.read'),
    pages: t('library.book.readComic'),
    audio: t('library.book.listen'),
    pdf: t('library.book.readPdf'),
  };
}

function readerPath(detail: WebPublicationDetail, kind: ReaderKind): string {
  return `/books/${String(detail.card.id)}/read?as=${kind}`;
}

function PrimaryRead({
  detail,
  kind,
}: {
  detail: WebPublicationDetail;
  kind: ReaderKind;
}): ReactNode {
  const { t } = useTranslation();
  const labels = useReaderLabels();
  const progress = detail.card.progress;
  const finished = progress?.finished === true;
  const value = finished ? 1 : (progress?.progression ?? 0);
  const resume = progress !== null && !finished && progress.progression > 0;
  const percent = Math.round(value * 100);
  let note: string | null = null;
  if (finished) {
    note = t('library.book.finished');
  } else if (resume) {
    note = t('library.progress.percent', { percent });
  }
  return (
    <Link to={readerPath(detail, kind)} className={styles.cta}>
      <span className={styles.ring}>
        <svg className={styles.ringGauge} viewBox="0 0 42 42" aria-hidden="true" focusable="false">
          <circle className={styles.ringTrack} cx={21} cy={21} r={RING_RADIUS} />
          <circle
            className={styles.ringValue}
            cx={21}
            cy={21}
            r={RING_RADIUS}
            strokeDasharray={RING_LENGTH}
            strokeDashoffset={RING_LENGTH * (1 - value)}
          />
        </svg>
        <Icon
          name={kind === 'audio' ? 'headphones' : 'play'}
          size={18}
          className={styles.ringIcon}
        />
      </span>
      <span className={styles.ctaText}>
        <span className={styles.ctaLabel}>{resume ? t('library.book.resume') : labels[kind]}</span>
        {note === null ? null : <span className={styles.ctaNote}>{note}</span>}
      </span>
    </Link>
  );
}

function MarkProgress({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const mark = useMarkProgress(detail.card.id);
  const progress = detail.card.progress;
  return (
    <>
      {progress?.finished === true ? null : (
        <button
          type="button"
          className={styles.item}
          disabled={mark.isPending}
          onClick={() => {
            mark.mutate(
              toDocument(
                { progression: 1 },
                { id: deviceId(), name: t('library.reader.deviceName') },
              ),
            );
          }}
        >
          <Icon name="check-circle" />
          <span className={styles.label}>{t('library.book.markRead')}</span>
        </button>
      )}
      {progress === null ? null : (
        <button
          type="button"
          className={styles.item}
          disabled={mark.isPending}
          onClick={() => {
            mark.mutate(null);
          }}
        >
          <Icon name="retry" />
          <span className={styles.label}>{t('library.book.markUnread')}</span>
        </button>
      )}
      {mark.isError ? <ErrorMessage error={mark.error} /> : null}
    </>
  );
}

function AdminActions({
  detail,
  onMatched,
}: {
  detail: WebPublicationDetail;
  onMatched: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const { open, setOpen, root, trigger, id: menuId } = useDisclosure<HTMLDivElement>();
  const card = detail.card;
  return (
    <div ref={root} className={styles.admin} data-open={open ? '' : undefined}>
      <span className={styles.divider} aria-hidden="true" />
      <button
        ref={trigger}
        type="button"
        className={cx(styles.item, styles.more)}
        aria-expanded={open}
        aria-controls={menuId}
        aria-label={t('library.book.moreActions')}
        onClick={() => {
          setOpen(!open);
        }}
      >
        <Icon name="more" />
        <span className={styles.label}>{t('library.book.more')}</span>
      </button>
      <div id={menuId} className={styles.adminItems}>
        <a className={styles.item} href={`/admin/publications/${String(card.id)}`}>
          <Icon name="edit" />
          <span className={styles.label}>{t('library.book.edit')}</span>
        </a>
        <FixMatch
          publicationId={card.id}
          title={card.title}
          author={card.authors[0]?.name ?? null}
          triggerClassName={styles.item}
          onApplied={onMatched}
        />
        <DeleteBook
          publicationId={card.id}
          title={card.title}
          triggerClassName={cx(styles.item, styles.danger)}
        />
      </div>
    </div>
  );
}

function useGlide(): {
  dock: RefObject<HTMLDivElement | null>;
  glide: RefObject<HTMLSpanElement | null>;
  handlers: {
    onPointerOver: (event: PointerEvent<HTMLDivElement>) => void;
    onPointerLeave: () => void;
    onFocus: (event: FocusEvent<HTMLDivElement>) => void;
    onBlur: (event: FocusEvent<HTMLDivElement>) => void;
  };
} {
  const dock = useRef<HTMLDivElement>(null);
  const glide = useRef<HTMLSpanElement>(null);
  const hide = (): void => {
    glide.current?.removeAttribute('data-visible');
  };
  useEffect(() => {
    const container = dock.current;
    if (container === null || typeof ResizeObserver === 'undefined') {
      return;
    }
    // A layout change leaves the highlight at stale coordinates, so drop it until the next hover or focus.
    const observer = new ResizeObserver(() => {
      glide.current?.removeAttribute('data-visible');
    });
    observer.observe(container);
    return () => {
      observer.disconnect();
    };
  }, []);
  const move = (target: EventTarget): void => {
    const indicator = glide.current;
    const container = dock.current;
    const item =
      target instanceof Element ? target.closest<HTMLElement>(`.${styles.item ?? ''}`) : null;
    const menu = item?.closest(`.${styles.adminItems ?? ''}`);
    if (
      indicator === null ||
      container === null ||
      item === null ||
      (menu instanceof HTMLElement && getComputedStyle(menu).display !== 'contents')
    ) {
      hide();
      return;
    }
    const box = container.getBoundingClientRect();
    const rect = item.getBoundingClientRect();
    const x = rect.left - box.left - container.clientLeft;
    const y = rect.top - box.top - container.clientTop;
    indicator.style.inlineSize = `${String(rect.width)}px`;
    indicator.style.blockSize = `${String(rect.height)}px`;
    indicator.style.transform = `translate(${String(x)}px, ${String(y)}px)`;
    indicator.setAttribute('data-visible', '');
  };
  return {
    dock,
    glide,
    handlers: {
      onPointerOver: (event) => {
        move(event.target);
      },
      onPointerLeave: () => {
        if (dock.current?.contains(document.activeElement) !== true) {
          hide();
        }
      },
      onFocus: (event) => {
        move(event.target);
      },
      onBlur: (event) => {
        if (
          !(event.nativeEvent.relatedTarget instanceof Node) ||
          !dock.current?.contains(event.nativeEvent.relatedTarget)
        ) {
          hide();
        }
      },
    },
  };
}

export function BookActions({
  detail,
  admin,
}: {
  detail: WebPublicationDetail;
  admin: boolean;
}): ReactNode {
  const { t } = useTranslation();
  const labels = useReaderLabels();
  const { dock, glide, handlers } = useGlide();
  const [primary, ...others] = READER_ORDER.filter((kind) => detail.readers[kind]);
  const [matchedId, setMatchedId] = useState<number | null>(null);
  return (
    <div className={styles.actions}>
      <div
        ref={dock}
        className={styles.dock}
        role="group"
        aria-label={t('library.book.actions')}
        {...handlers}
      >
        <span ref={glide} className={styles.glide} aria-hidden="true" />
        {primary === undefined ? null : <PrimaryRead detail={detail} kind={primary} />}
        <FavouriteButton detail={detail} className={styles.item} />
        {others.map((kind) => (
          <Link key={kind} to={readerPath(detail, kind)} className={styles.item}>
            <Icon name={READER_ICONS[kind]} />
            <span className={styles.label}>{labels[kind]}</span>
          </Link>
        ))}
        <MarkProgress detail={detail} />
        {admin ? (
          <AdminActions
            detail={detail}
            onMatched={() => {
              setMatchedId(detail.card.id);
            }}
          />
        ) : null}
      </div>
      {/* Kept outside the dock so the confirmation cannot reflow the dock's items. */}
      <Status
        tone="success"
        message={matchedId === detail.card.id ? t('library.fixMatch.applied') : null}
      />
    </div>
  );
}
