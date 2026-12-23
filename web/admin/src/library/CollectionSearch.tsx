import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { useCollections } from './api';
import styles from './browse.module.css';
import type { WebCollectionSummary } from './types';

const PICKER_SIZE = 20;

interface CollectionSearchProps {
  busy: boolean;
  disabled?: boolean;
  exclude?: ReadonlySet<number>;
  onAdd: (collection: WebCollectionSummary) => void;
}

function SearchField({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}): ReactNode {
  const { t } = useTranslation();
  const searchId = useId();
  return (
    <>
      <label htmlFor={searchId} className={ui.visuallyHidden}>
        {t('library.bulk.findCollection')}
      </label>
      <input
        id={searchId}
        type="search"
        className={styles.select}
        placeholder={t('library.bulk.findCollection')}
        value={value}
        onChange={(event) => {
          onChange(event.target.value);
        }}
      />
    </>
  );
}

function useOptions(query: string, exclude: ReadonlySet<number> | undefined) {
  const result = useCollections();
  const all = result.data ?? [];
  const needle = query.trim().toLocaleLowerCase();
  const matched = all.filter(
    (item) => needle === '' || item.name.toLocaleLowerCase().includes(needle),
  );
  const items = matched.slice(0, PICKER_SIZE);
  return {
    loaded: result.data !== undefined,
    shown: items.length,
    total: matched.length,
    options: items.filter((item) => exclude?.has(item.id) !== true),
  };
}

export function CollectionSearch({
  busy,
  disabled = false,
  exclude,
  onAdd,
}: CollectionSearchProps): ReactNode {
  const { t } = useTranslation();
  const pickerId = useId();
  const [query, setQuery] = useState('');
  const [target, setTarget] = useState<number | null>(null);
  const { loaded, shown, total, options } = useOptions(query, exclude);
  const chosen = options.find((item) => item.id === target) ?? options[0];
  if (loaded && total === 0 && query === '') {
    return <span className={ui.hint}>{t('library.bulk.noCollections')}</span>;
  }
  return (
    <span className={styles.bulkGroup}>
      {query !== '' || total > PICKER_SIZE ? (
        <SearchField
          value={query}
          onChange={(value) => {
            setQuery(value);
            setTarget(null);
          }}
        />
      ) : null}
      <label htmlFor={pickerId} className={ui.visuallyHidden}>
        {t('library.bulk.collection')}
      </label>
      <select
        id={pickerId}
        className={styles.select}
        value={chosen?.id ?? ''}
        disabled={chosen === undefined}
        onChange={(event) => {
          setTarget(Number(event.target.value));
        }}
      >
        {chosen === undefined ? (
          <option value="">{t('library.bulk.noMatchingCollections')}</option>
        ) : null}
        {options.map((item) => (
          <option key={item.id} value={item.id}>
            {item.name}
          </option>
        ))}
      </select>
      <button
        type="button"
        className={ui.button}
        disabled={disabled || busy || chosen === undefined}
        onClick={() => {
          if (chosen !== undefined) {
            onAdd(chosen);
          }
        }}
      >
        <Icon name="plus" size={16} />
        {t('library.bulk.addToCollection')}
      </button>
      {total > shown ? (
        <span className={ui.hint} role="status">
          {t('library.bulk.moreCollections', { shown, total })}
        </span>
      ) : null}
    </span>
  );
}
