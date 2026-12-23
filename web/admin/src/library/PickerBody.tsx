import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionMemberships } from './collectionsApi';
import { ErrorMessage } from '../components/Feedback';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { useCollections, useFavourite } from './api';
import styles from './collectionPicker.module.css';
import { CollectionRow, FavouriteRow, NewCollection, PickerFooter } from './PickerRows';
import type { WebCollectionSummary, WebPublicationDetail } from './types';
import { usePickerActions } from './usePickerActions';

/** Above this many collections the picker offers a search box, as the app does. */
const SEARCH_THRESHOLD = 6;

function PickerSearch({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.search}>
      <Icon name="search" size={18} />
      <input
        className={ui.input}
        type="search"
        value={value}
        placeholder={t('library.picker.search')}
        aria-label={t('library.picker.search')}
        onChange={(event) => {
          onChange(event.target.value);
        }}
      />
    </div>
  );
}

function EmptyHint({
  loaded,
  total,
  shown,
}: {
  loaded: boolean;
  total: number;
  shown: number;
}): ReactNode {
  const { t } = useTranslation();
  if (!loaded || shown > 0) {
    return null;
  }
  return (
    <p className={ui.hint}>
      {total === 0 ? t('library.picker.none') : t('library.picker.noMatch')}
    </p>
  );
}

function matching(
  all: readonly WebCollectionSummary[],
  needle: string,
): readonly WebCollectionSummary[] {
  return needle === '' ? all : all.filter((item) => item.name.toLocaleLowerCase().includes(needle));
}

export function PickerBody({
  detail,
  titleId,
  onClose,
}: {
  detail: WebPublicationDetail;
  titleId: string;
  onClose: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const publicationId = detail.card.id;
  const collections = useCollections();
  const memberships = useCollectionMemberships(publicationId);
  const favourite = useFavourite(publicationId);
  const [query, setQuery] = useState('');
  const contains = new Set(
    (memberships.data ?? []).filter((item) => item.contains).map((item) => item.id),
  );
  const picker = usePickerActions(publicationId, contains);
  const all = collections.data ?? [];
  const needle = query.trim().toLocaleLowerCase();
  const shown = matching(all, needle);
  const favourited = favourite.isPending ? favourite.variables : detail.favourite;
  return (
    <>
      <div className={styles.head}>
        <div>
          <h2 id={titleId}>{t('library.picker.title')}</h2>
          <p className={ui.hint}>
            {t('library.picker.subtitle', { title: detail.card.title, count: contains.size })}
          </p>
        </div>
        <button
          type="button"
          className={styles.close}
          aria-label={t('common.close')}
          onClick={onClose}
        >
          <Icon name="close" size={18} />
        </button>
      </div>
      {all.length > SEARCH_THRESHOLD ? <PickerSearch value={query} onChange={setQuery} /> : null}
      <ul className={styles.list} aria-label={t('library.picker.yours')}>
        {needle === '' ? (
          <FavouriteRow
            checked={favourited}
            busy={favourite.isPending}
            onToggle={() => {
              picker.clearFeedback();
              favourite.mutate(!detail.favourite);
            }}
          />
        ) : null}
        {shown.map((collection) => (
          <CollectionRow
            key={collection.id}
            collection={collection}
            checked={picker.isChecked(collection.id)}
            busy={picker.overrides.has(collection.id) || memberships.data === undefined}
            onToggle={() => {
              picker.toggle(collection);
            }}
          />
        ))}
      </ul>
      <EmptyHint loaded={collections.isSuccess} total={all.length} shown={shown.length} />
      <NewCollection busy={picker.action.isPending} onCreate={picker.create} />
      {picker.action.isError ? <ErrorMessage error={picker.action.error} /> : null}
      {favourite.isError ? <ErrorMessage error={favourite.error} /> : null}
      <PickerFooter
        feedback={picker.feedback}
        busy={picker.action.isPending}
        onUndo={picker.undo}
        onClose={onClose}
      />
    </>
  );
}
