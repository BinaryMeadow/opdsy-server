import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionDetail } from '../api/collections';
import { useCollectionAction } from '../api/collections';
import { usePublications } from '../api/publications';
import { Field } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import { Card } from '../components/Page';
import { Pager } from '../components/Pager';
import { TableWrap } from '../components/TableWrap';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';

export function CollectionAddBooks({ collection }: { collection: CollectionDetail }): ReactNode {
  const { t } = useTranslation();
  const [query, setQuery] = useState('');
  const [skip, setSkip] = useState(0);
  const debounced = useDebounced(query.trim(), 300);
  const publications = usePublications(debounced, null, skip);
  const action = useCollectionAction();
  const [status, setStatus] = useState<string | null>(null);
  const members = new Set(collection.items.map((item) => item.publicationId));
  return (
    <Card title={t('collections.addBooks')} icon="plus">
      <Field label={t('collections.findBooks')}>
        {({ id, describedBy }) => (
          <input
            id={id}
            type="search"
            className={styles.input}
            aria-describedby={describedBy}
            value={query}
            onChange={(event) => {
              setQuery(event.target.value);
              setSkip(0);
            }}
          />
        )}
      </Field>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <Status message={status} />
      <QueryState query={publications}>
        {(page) =>
          page.items.length === 0 ? (
            <p className={styles.muted}>{t('collections.noMatches')}</p>
          ) : (
            <div className={styles.stack}>
              <TableWrap label={t('collections.addBooks')}>
                <table className={styles.table} data-testid="collection-candidates">
                  <caption className={styles.visuallyHidden}>{t('collections.addBooks')}</caption>
                  <thead>
                    <tr>
                      <th scope="col">{t('publications.titleColumn')}</th>
                      <th scope="col">{t('publications.authors')}</th>
                      <th scope="col">
                        <span className={styles.visuallyHidden}>{t('collections.addBooks')}</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {page.items.map((item) => (
                      <tr key={item.id}>
                        <td>{item.title}</td>
                        <td>{item.authors ?? ''}</td>
                        <td>
                          {members.has(item.id) ? (
                            <span className={styles.badgeSuccess}>
                              {t('collections.inCollection')}
                            </span>
                          ) : (
                            <button
                              type="button"
                              className={styles.button}
                              disabled={action.isPending}
                              aria-label={t('collections.addNamed', { title: item.title })}
                              onClick={() => {
                                action.mutate(
                                  {
                                    kind: 'add',
                                    id: collection.id,
                                    publicationIds: [item.id],
                                  },
                                  {
                                    onSuccess: () => {
                                      setStatus(t('collections.added', { title: item.title }));
                                    },
                                  },
                                );
                              }}
                            >
                              <Icon name="plus" size={16} />
                              {t('collections.addBook')}
                            </button>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </TableWrap>
              <Pager total={page.total} skip={page.skip} take={page.take} onChange={setSkip} />
            </div>
          )
        }
      </QueryState>
    </Card>
  );
}
