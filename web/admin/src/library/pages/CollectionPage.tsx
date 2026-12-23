import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import { Pager } from '../../components/Pager';
import { useSelection } from '../../hooks/selection';
import { usePageSize } from '../../store/preferences';
import ui from '../../styles/ui.module.css';
import { useCollection } from '../api';
import { BookGrid } from '../Cards';
import { CollectionFormDialog, editable } from '../CollectionFormDialog';
import styles from '../collections.module.css';
import { DeleteCollection } from '../DeleteCollection';
import { LibraryPage } from '../LibraryPage';
import type { WebCollectionDetail, WebCollectionOrder } from '../types';
import { ReorderList, SelectBar } from './CollectionEditing';
import { listingTitle } from './ListingPages';

type Mode = 'view' | 'select' | 'reorder';

function CollectionToolbar({
  collection,
  order,
  mode,
  onOrder,
  onMode,
}: {
  collection: WebCollectionDetail;
  order: WebCollectionOrder;
  mode: Mode;
  onOrder: (order: WebCollectionOrder) => void;
  onMode: (mode: Mode) => void;
}): ReactNode {
  const { t } = useTranslation();
  if (collection.total === 0) {
    return null;
  }
  return (
    <div className={styles.toolbar}>
      <label className={styles.toolbarGroup}>
        <span className={ui.label}>{t('library.collection.order')}</span>
        <select
          className={cx(ui.input, styles.order)}
          value={order}
          disabled={mode !== 'view'}
          onChange={(event) => {
            onOrder(event.target.value as WebCollectionOrder);
          }}
        >
          <option value="position">{t('library.collection.orderPosition')}</option>
          <option value="added">{t('library.collection.orderAdded')}</option>
          <option value="title">{t('library.collection.orderTitle')}</option>
        </select>
      </label>
      {mode === 'view' ? (
        <span className={styles.toolbarGroup}>
          <button
            type="button"
            className={ui.button}
            onClick={() => {
              onMode('select');
            }}
          >
            <Icon name="check" size={18} />
            {t('library.collection.select')}
          </button>
          <button
            type="button"
            className={ui.button}
            disabled={order !== 'position' || collection.total < 2}
            title={
              order === 'position'
                ? t('library.collection.reorderTooltip')
                : t('library.collection.reorderDisabled')
            }
            onClick={() => {
              onMode('reorder');
            }}
          >
            <Icon name="drag" size={18} />
            {t('library.collection.reorder')}
          </button>
        </span>
      ) : null}
    </div>
  );
}

function CollectionBody({
  collection,
  skip,
  take,
  order,
  onPage,
  onOrder,
}: {
  collection: WebCollectionDetail;
  skip: number;
  take: number;
  order: WebCollectionOrder;
  onPage: (skip: number) => void;
  onOrder: (order: WebCollectionOrder) => void;
}): ReactNode {
  const { t } = useTranslation();
  const [mode, setMode] = useState<Mode>('view');
  const [selected, toggle, , clear] = useSelection();
  const finish = (): void => {
    setMode('view');
    clear();
  };
  if (collection.total === 0) {
    return (
      <EmptyState
        icon="collection"
        title={t('library.collection.emptyTitle')}
        message={t('library.collection.emptyMessage')}
        action={
          <Link to="/browse" className={ui.primary}>
            {t('library.collection.browse')}
          </Link>
        }
      />
    );
  }
  return (
    <>
      <CollectionToolbar
        collection={collection}
        order={order}
        mode={mode}
        onOrder={onOrder}
        onMode={setMode}
      />
      {mode === 'reorder' ? (
        <ReorderList
          collectionId={collection.id}
          cards={collection.items}
          offset={skip}
          onDone={finish}
        />
      ) : (
        <>
          <BookGrid
            cards={collection.items}
            selected={mode === 'select' ? selected : undefined}
            onToggle={mode === 'select' ? toggle : undefined}
          />
          <Pager total={collection.total} skip={skip} take={take} onChange={onPage} />
          {mode === 'select' ? (
            <SelectBar collectionId={collection.id} selected={selected} onDone={finish} />
          ) : null}
        </>
      )}
    </>
  );
}

export function CollectionPage(): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const id = Number(useParams().id);
  const take = usePageSize();
  const [skip, setSkip] = useState(0);
  const [order, setOrder] = useState<WebCollectionOrder>('position');
  const [editing, setEditing] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const query = useCollection(id, skip, take, order);
  const collection = query.data;
  return (
    <LibraryPage
      eyebrow={t('library.collections.eyebrow')}
      title={listingTitle(t, collection?.name, query.isError)}
      description={collection?.description ?? undefined}
      actions={
        collection === undefined ? null : (
          <>
            <button
              type="button"
              className={ui.button}
              onClick={() => {
                setEditing(true);
              }}
            >
              <Icon name="edit" size={18} />
              {t('library.collections.edit')}
            </button>
            <button
              type="button"
              className={ui.button}
              onClick={() => {
                setDeleting(true);
              }}
            >
              <Icon name="trash" size={18} />
              {t('library.collections.delete')}
            </button>
          </>
        )
      }
    >
      <QueryState query={query} lines={6}>
        {(detail) => (
          <CollectionBody
            key={`${String(skip)}-${order}`}
            collection={detail}
            skip={skip}
            take={take}
            order={order}
            onPage={setSkip}
            onOrder={(next) => {
              setOrder(next);
              setSkip(0);
            }}
          />
        )}
      </QueryState>
      {collection === undefined ? null : (
        <>
          <CollectionFormDialog
            open={editing}
            collection={editable(collection)}
            onClose={() => {
              setEditing(false);
            }}
          />
          <DeleteCollection
            collection={deleting ? { id, name: collection.name, count: collection.total } : null}
            onClose={() => {
              setDeleting(false);
            }}
            onDeleted={() => {
              void navigate('/collections');
            }}
          />
        </>
      )}
    </LibraryPage>
  );
}
