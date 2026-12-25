import type { ReactNode } from 'react';
import { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useCollectionAction } from '../collectionsApi';
import { EmptyState } from '../../components/EmptyState';
import { QueryState } from '../../components/Feedback';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import { useDismiss } from '../../hooks/useDismiss';
import ui from '../../styles/ui.module.css';
import { useCollections } from '../api';
import type { EditableCollection } from '../CollectionFormDialog';
import { CollectionFormDialog, editable } from '../CollectionFormDialog';
import styles from '../collections.module.css';
import { DeleteCollection } from '../DeleteCollection';
import libraryStyles from '../library.module.css';
import { LibraryPage } from '../LibraryPage';
import type { WebCollectionSummary } from '../types';

/** The first book's cover, the name when that book has no cover, or an empty frame. */
function CollectionCover({ collection }: { collection: WebCollectionSummary }): ReactNode {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);
  if (collection.count === 0) {
    return (
      <div className={cx(libraryStyles.cover, styles.emptyCover)} aria-hidden="true">
        <Icon name="collection" size={32} />
        <span>{t('library.collections.noBooks')}</span>
      </div>
    );
  }
  return (
    <div className={libraryStyles.cover} aria-hidden="true">
      {collection.cover === null || failed ? (
        <div className={cx(libraryStyles.placeholder, styles.placeholderClear)}>
          <span className={libraryStyles.placeholderTitle}>{collection.name}</span>
        </div>
      ) : (
        <img
          src={collection.cover}
          alt=""
          loading="lazy"
          decoding="async"
          onError={() => {
            setFailed(true);
          }}
        />
      )}
      <span className={libraryStyles.kindBadge}>
        <Icon name="collection" size={16} />
      </span>
    </div>
  );
}

function CardMenu({
  collection,
  onEdit,
  onDelete,
}: {
  collection: WebCollectionSummary;
  onEdit: () => void;
  onDelete: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const wrap = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const action = useCollectionAction();
  const close = useCallback((refocus: boolean) => {
    setOpen(false);
    if (refocus) {
      button.current?.focus();
    }
  }, []);
  useDismiss(open, close, wrap);
  const choose = (run: () => void): void => {
    setOpen(false);
    run();
  };
  return (
    <div className={styles.menuWrap} ref={wrap}>
      <button
        ref={button}
        type="button"
        className={cx(ui.ghost, styles.menuButton)}
        aria-label={t('library.collections.options', { name: collection.name })}
        title={t('library.collections.optionsTooltip')}
        aria-expanded={open}
        aria-controls={open ? `collection-menu-${String(collection.id)}` : undefined}
        onClick={() => {
          setOpen(!open);
        }}
      >
        <Icon name="more" size={20} />
      </button>
      {open ? (
        <ul id={`collection-menu-${String(collection.id)}`} className={styles.menu}>
          <li>
            <button
              type="button"
              className={ui.ghost}
              onClick={() => {
                choose(onEdit);
              }}
            >
              <Icon name="edit" size={18} />
              {t('library.collections.edit')}
            </button>
          </li>
          <li>
            <button
              type="button"
              className={ui.ghost}
              onClick={() => {
                choose(() => {
                  action.mutate({
                    kind: 'update',
                    id: collection.id,
                    fields: { showOnHome: !collection.showOnHome },
                  });
                });
              }}
            >
              <Icon name="home" size={18} />
              {collection.showOnHome
                ? t('library.collections.hideFromHome')
                : t('library.collections.showOnHome')}
            </button>
          </li>
          <li>
            <button
              type="button"
              className={ui.ghost}
              onClick={() => {
                choose(onDelete);
              }}
            >
              <Icon name="trash" size={18} />
              {t('library.collections.delete')}
            </button>
          </li>
        </ul>
      ) : null}
    </div>
  );
}

function CollectionCard({
  collection,
  onEdit,
  onDelete,
}: {
  collection: WebCollectionSummary;
  onEdit: () => void;
  onDelete: () => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <li className={libraryStyles.card}>
      <Link to={`/collections/${String(collection.id)}`} className={libraryStyles.cardLink}>
        <CollectionCover collection={collection} />
        <h3 className={libraryStyles.cardTitle}>{collection.name}</h3>
      </Link>
      <p className={styles.meta}>
        <span>{t('library.listing.count', { count: collection.count })}</span>
        {collection.showOnHome ? (
          <span className={ui.badgeAccent}>{t('library.picker.onHome')}</span>
        ) : null}
      </p>
      {collection.description === null ? null : (
        <p className={styles.description}>{collection.description}</p>
      )}
      <CardMenu collection={collection} onEdit={onEdit} onDelete={onDelete} />
    </li>
  );
}

export function CollectionsPage(): ReactNode {
  const { t } = useTranslation();
  const query = useCollections();
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<EditableCollection | null>(null);
  const [deleting, setDeleting] = useState<WebCollectionSummary | null>(null);
  return (
    <LibraryPage
      title={t('library.collections.title')}
      description={t('library.collections.description')}
      actions={
        <button
          type="button"
          className={ui.primary}
          onClick={() => {
            setCreating(true);
          }}
        >
          <Icon name="plus" size={18} />
          {t('library.collections.new')}
        </button>
      }
    >
      <p className={styles.privacy}>
        <Icon name="lock" size={16} />
        {t('library.collections.privacy')}
      </p>
      <QueryState query={query} lines={6}>
        {(items) =>
          items.length === 0 ? (
            <EmptyState
              icon="collection"
              title={t('library.collections.emptyTitle')}
              message={t('library.collections.emptyMessage')}
            />
          ) : (
            <ul className={libraryStyles.grid}>
              {items.map((collection) => (
                <CollectionCard
                  key={collection.id}
                  collection={collection}
                  onEdit={() => {
                    setEditing(editable(collection));
                  }}
                  onDelete={() => {
                    setDeleting(collection);
                  }}
                />
              ))}
            </ul>
          )
        }
      </QueryState>
      <CollectionFormDialog
        open={creating || editing !== null}
        collection={editing}
        onClose={() => {
          setCreating(false);
          setEditing(null);
        }}
      />
      <DeleteCollection
        collection={deleting}
        onClose={() => {
          setDeleting(null);
        }}
      />
    </LibraryPage>
  );
}
