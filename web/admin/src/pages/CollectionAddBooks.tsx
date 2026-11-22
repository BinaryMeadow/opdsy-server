import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionDetail } from '../api/collections';
import { useCollectionAction } from '../api/collections';
import { usePublications } from '../api/publications';
import { Field } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Card } from '../components/Page';
import { Pager } from '../components/Pager';
import { withIds } from '../hooks/selection';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';
import { CollectionBulkAdd } from './CollectionBulkAdd';
import { CollectionCandidates } from './CollectionCandidates';
import formStyles from './forms.module.css';

interface Filters {
  query: string;
  author: string;
  series: string;
}

const FILTER_KEYS = ['query', 'author', 'series'] as const;

function FilterFields({
  filters,
  onChange,
}: {
  filters: Filters;
  onChange: (next: Filters) => void;
}): ReactNode {
  const { t } = useTranslation();
  const labels: Record<keyof Filters, string> = {
    query: t('collections.findBooks'),
    author: t('collections.filterAuthor'),
    series: t('collections.filterSeries'),
  };
  return (
    <div role="search" className={formStyles.formGrid}>
      {FILTER_KEYS.map((key) => (
        <Field key={key} label={labels[key]}>
          {({ id, describedBy }) => (
            <input
              id={id}
              type="search"
              className={styles.input}
              aria-describedby={describedBy}
              value={filters[key]}
              onChange={(event) => {
                onChange({ ...filters, [key]: event.target.value });
              }}
            />
          )}
        </Field>
      ))}
    </div>
  );
}

function useSelection(): [
  ReadonlySet<number>,
  (ids: readonly number[], on: boolean) => void,
  () => void,
] {
  const [selected, setSelected] = useState<ReadonlySet<number>>(new Set());
  return [
    selected,
    (ids, on) => {
      setSelected((current) => withIds(current, ids, on));
    },
    () => {
      setSelected(new Set());
    },
  ];
}

export function CollectionAddBooks({ collection }: { collection: CollectionDetail }): ReactNode {
  const { t } = useTranslation();
  const [filters, setFilters] = useState<Filters>({ query: '', author: '', series: '' });
  const [skip, setSkip] = useState(0);
  const query = useDebounced(filters.query.trim(), 300);
  const author = useDebounced(filters.author.trim(), 300);
  const series = useDebounced(filters.series.trim(), 300);
  const publications = usePublications(query, null, skip, { author, series });
  const action = useCollectionAction();
  const [selected, toggle, clear] = useSelection();
  const [status, setStatus] = useState<string | null>(null);
  const members = new Set(collection.items.map((item) => item.publicationId));
  return (
    <Card title={t('collections.addBooks')} icon="plus">
      <FilterFields
        filters={filters}
        onChange={(next) => {
          setFilters(next);
          setSkip(0);
        }}
      />
      <CollectionBulkAdd
        collectionId={collection.id}
        pending={[...selected].filter((id) => !members.has(id))}
        filters={{ query, libraryId: null, author, series }}
        total={publications.data?.total ?? 0}
        onDone={(message) => {
          setStatus(message);
          clear();
        }}
      />
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <Status tone="success" message={status} />
      <QueryState query={publications}>
        {(page) =>
          page.items.length === 0 ? (
            <p className={styles.muted}>{t('collections.noMatches')}</p>
          ) : (
            <div className={styles.stack}>
              <CollectionCandidates
                items={page.items}
                members={members}
                selected={selected}
                busy={action.isPending}
                onSelect={toggle}
                onAdd={(item) => {
                  action.mutate(
                    { kind: 'add', id: collection.id, publicationIds: [item.id] },
                    {
                      onSuccess: () => {
                        setStatus(t('collections.added', { title: item.title }));
                      },
                    },
                  );
                }}
              />
              <Pager total={page.total} skip={page.skip} take={page.take} onChange={setSkip} />
            </div>
          )
        }
      </QueryState>
    </Card>
  );
}
