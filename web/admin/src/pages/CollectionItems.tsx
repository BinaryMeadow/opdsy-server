import type { ReactNode } from 'react';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { CollectionItem } from '../api/collections';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { useDragEvents } from '../hooks/useDragEvents';
import styles from '../styles/ui.module.css';
import local from './CollectionItems.module.css';
import { moveItem } from './collectionOrder';

interface CollectionItemsProps {
  items: readonly CollectionItem[];
  busy: boolean;
  onReorder: (items: CollectionItem[], moved: CollectionItem) => void;
  onRemove: (item: CollectionItem) => void;
}

interface RowProps {
  item: CollectionItem;
  index: number;
  count: number;
  busy: boolean;
  dragging: boolean;
  onMove: (from: number, to: number) => void;
  onRemove: (item: CollectionItem) => void;
  drag: {
    start: (index: number) => void;
    over: (event: DragEvent, index: number) => void;
    end: () => void;
  };
}

function ItemRow({
  item,
  index,
  count,
  busy,
  dragging,
  onMove,
  onRemove,
  drag,
}: RowProps): ReactNode {
  const { t } = useTranslation();
  const row = useRef<HTMLLIElement>(null);
  useDragEvents(row, {
    dragstart: () => {
      drag.start(index);
    },
    dragover: (event) => {
      drag.over(event, index);
    },
    dragend: drag.end,
    drop: (event) => {
      event.preventDefault();
      drag.end();
    },
  });
  return (
    <li className={cx(local.item, dragging && local.dragging)} ref={row} draggable={!busy}>
      <span className={local.handle} aria-hidden="true">
        <Icon name="drag" size={18} />
      </span>
      <span className={local.position}>{index + 1}</span>
      <span className={local.text}>
        <Link to={`/publications/${String(item.publicationId)}`}>{item.title}</Link>
        {item.authors === null ? null : <span className={styles.caption}>{item.authors}</span>}
      </span>
      {item.unavailable ? (
        <span className={styles.badgeWarning}>{t('collections.unavailable')}</span>
      ) : null}
      <span className={local.actions}>
        <button
          type="button"
          className={styles.ghost}
          disabled={busy || index === 0}
          aria-label={t('collections.moveUp', { title: item.title })}
          onClick={() => {
            onMove(index, index - 1);
          }}
        >
          <Icon name="sort-ascending" size={18} />
        </button>
        <button
          type="button"
          className={styles.ghost}
          disabled={busy || index === count - 1}
          aria-label={t('collections.moveDown', { title: item.title })}
          onClick={() => {
            onMove(index, index + 1);
          }}
        >
          <Icon name="sort-descending" size={18} />
        </button>
        <button
          type="button"
          className={styles.ghost}
          disabled={busy}
          aria-label={t('collections.removeItem', { name: item.title })}
          onClick={() => {
            onRemove(item);
          }}
        >
          <Icon name="trash" size={18} />
        </button>
      </span>
    </li>
  );
}

export function CollectionItems({
  items,
  busy,
  onReorder,
  onRemove,
}: CollectionItemsProps): ReactNode {
  const [order, setOrder] = useState<CollectionItem[] | null>(null);
  const [dragged, setDragged] = useState<number | null>(null);
  const shown = order ?? [...items];
  const move = (from: number, to: number): void => {
    const next = moveItem(shown, from, to);
    const moved = shown[from];
    if (moved !== undefined) {
      onReorder(next, moved);
    }
  };
  const drag = {
    start: (index: number): void => {
      setDragged(index);
      setOrder([...items]);
    },
    over: (event: DragEvent, index: number): void => {
      if (dragged === null) {
        return;
      }
      event.preventDefault();
      if (index !== dragged) {
        setOrder(moveItem(shown, dragged, index));
        setDragged(index);
      }
    },
    end: (): void => {
      const moved = dragged === null ? undefined : shown[dragged];
      if (order !== null && moved !== undefined) {
        onReorder(order, moved);
      }
      setDragged(null);
      setOrder(null);
    },
  };
  return (
    <ol className={local.list}>
      {shown.map((item, index) => (
        <ItemRow
          key={item.publicationId}
          item={item}
          index={index}
          count={shown.length}
          busy={busy}
          dragging={dragged === index}
          onMove={move}
          onRemove={onRemove}
          drag={drag}
        />
      ))}
    </ol>
  );
}
