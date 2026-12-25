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
import { SelectBar } from './CollectionEditing';
import { listingTitle } from './ListingPages';

type Mode = 'view' | 'select';

function CollectionToolbar({
  order,
  mode,
  onOrder,
}: {
  order: WebCollectionOrder;
  mode: Mode;
  onOrder: (order: WebCollectionOrder) => void;
}): ReactNode {
  const { t } = useTranslation();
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
    </div>
  );
}

function CollectionBody({
  collection,
  skip,
  take,
  order,
  mode,
  selected,
  onPage,
  onOrder,
  onToggle,
  onDone,
}: {
  collection: WebCollectionDetail;
  skip: number;
  take: number;
  order: WebCollectionOrder;
  mode: Mode;
  selected: ReadonlySet<number>;
  onPage: (skip: number) => void;
  onOrder: (order: WebCollectionOrder) => void;
  onToggle: (id: number) => void;
  onDone: () => void;
}): ReactNode {
  const { t } = useTranslation();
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
      <CollectionToolbar order={order} mode={mode} onOrder={onOrder} />
      <BookGrid
        cards={collection.items}
        selected={mode === 'select' ? selected : undefined}
        onToggle={mode === 'select' ? onToggle : undefined}
      />
      <Pager total={collection.total} skip={skip} take={take} onChange={onPage} />
      {mode === 'select' ? (
        <SelectBar collectionId={collection.id} selected={selected} onDone={onDone} />
      ) : null}
    </>
  );
}

function CollectionActions({
  canSelect,
  onEdit,
  onSelect,
  onDelete,
}: {
  canSelect: boolean;
  onEdit: () => void;
  onSelect: () => void;
  onDelete: () => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      <button type="button" className={ui.button} onClick={onEdit}>
        <Icon name="edit" size={18} />
        {t('library.collections.edit')}
      </button>
      {canSelect ? (
        <button type="button" className={ui.button} onClick={onSelect}>
          <Icon name="check" size={18} />
          {t('library.collection.select')}
        </button>
      ) : null}
      <button type="button" className={ui.button} onClick={onDelete}>
        <Icon name="trash" size={18} />
        {t('library.collections.delete')}
      </button>
    </>
  );
}

function CollectionDialogs({
  collection,
  editing,
  deleting,
  onCloseEdit,
  onCloseDelete,
}: {
  collection: WebCollectionDetail;
  editing: boolean;
  deleting: boolean;
  onCloseEdit: () => void;
  onCloseDelete: () => void;
}): ReactNode {
  const navigate = useNavigate();
  return (
    <>
      <CollectionFormDialog
        open={editing}
        collection={editable(collection)}
        onClose={onCloseEdit}
      />
      <DeleteCollection
        collection={
          deleting ? { id: collection.id, name: collection.name, count: collection.total } : null
        }
        onClose={onCloseDelete}
        onDeleted={() => {
          void navigate('/collections');
        }}
      />
    </>
  );
}

export function CollectionPage(): ReactNode {
  const { t } = useTranslation();
  const id = Number(useParams().id);
  const take = usePageSize();
  const [skip, setSkip] = useState(0);
  const [order, setOrder] = useState<WebCollectionOrder>('position');
  const [editing, setEditing] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [mode, setMode] = useState<Mode>('view');
  const [selected, toggle, , clear] = useSelection();
  const query = useCollection(id, skip, take, order);
  const collection = query.data;
  const finish = (): void => {
    setMode('view');
    clear();
  };
  return (
    <LibraryPage
      eyebrow={t('library.collections.eyebrow')}
      title={listingTitle(t, collection?.name, query.isError)}
      description={collection?.description ?? undefined}
      actions={
        collection === undefined ? null : (
          <CollectionActions
            canSelect={mode === 'view' && collection.total > 0}
            onEdit={() => {
              setEditing(true);
            }}
            onSelect={() => {
              setMode('select');
            }}
            onDelete={() => {
              setDeleting(true);
            }}
          />
        )
      }
    >
      <QueryState query={query} lines={6}>
        {(detail) => (
          <CollectionBody
            collection={detail}
            skip={skip}
            take={take}
            order={order}
            mode={mode}
            selected={selected}
            onPage={(next) => {
              finish();
              setSkip(next);
            }}
            onOrder={(next) => {
              finish();
              setOrder(next);
              setSkip(0);
            }}
            onToggle={toggle}
            onDone={finish}
          />
        )}
      </QueryState>
      {collection === undefined ? null : (
        <CollectionDialogs
          collection={collection}
          editing={editing}
          deleting={deleting}
          onCloseEdit={() => {
            setEditing(false);
          }}
          onCloseDelete={() => {
            setDeleting(false);
          }}
        />
      )}
    </LibraryPage>
  );
}
