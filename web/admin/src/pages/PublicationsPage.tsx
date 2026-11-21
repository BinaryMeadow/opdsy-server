import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries } from '../api/libraries';
import { usePublications } from '../api/publications';
import type { PublicationListItem } from '../api/types';
import { Field } from '../components/Field';
import { QueryState } from '../components/Feedback';
import { formatDateTime, formatNumber } from '../components/format';
import { LibraryPicker } from '../components/LibraryPicker';
import { Page } from '../components/Page';
import { Pager } from '../components/Pager';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { TableWrap } from '../components/TableWrap';

function Results({ items }: { items: readonly PublicationListItem[] }): ReactNode {
  const { t } = useTranslation();
  return (
    <TableWrap label={t('publications.title')}>
      <table className={styles.table} data-testid="publications">
        <caption className={styles.visuallyHidden}>{t('publications.title')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('publications.titleColumn')}</th>
            <th scope="col">{t('publications.authors')}</th>
            <th scope="col">{t('publications.modified')}</th>
            <th scope="col">{t('publications.status')}</th>
          </tr>
        </thead>
        <tbody>
          {items.map((item) => (
            <tr key={item.id}>
              <td>
                <Link to={`/publications/${String(item.id)}`}>{item.title}</Link>
              </td>
              <td>{item.authors ?? ''}</td>
              <td>{formatDateTime(item.modified)}</td>
              <td>
                <div className={styles.row}>
                  {item.unavailable ? (
                    <span className={styles.badgeDanger}>{t('publications.unavailable')}</span>
                  ) : null}
                  {item.hasOverride ? (
                    <span className={styles.badgeAccent}>{t('publications.edited')}</span>
                  ) : null}
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}

export function PublicationsPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const [query, setQuery] = useState('');
  const [libraryId, setLibraryId] = useState<number | null>(null);
  const [skip, setSkip] = useState(0);
  const debounced = useDebounced(query.trim(), 300);
  const publications = usePublications(debounced, libraryId, skip);
  return (
    <Page
      icon="publications"
      title={t('publications.title')}
      description={t('publications.description')}
    >
      <div role="search" className={formStyles.formGrid}>
        <Field label={t('publications.search')}>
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
        <LibraryPicker
          allowAll
          libraries={libraries.data ?? []}
          value={libraryId}
          onChange={(id) => {
            setLibraryId(id);
            setSkip(0);
          }}
        />
      </div>
      <QueryState query={publications}>
        {(page) => (
          <div className={styles.stack}>
            <p className={styles.muted} role="status">
              {t('publications.count', { count: page.total, formatted: formatNumber(page.total) })}
            </p>
            {page.items.length === 0 ? null : <Results items={page.items} />}
            <Pager total={page.total} skip={page.skip} take={page.take} onChange={setSkip} />
          </div>
        )}
      </QueryState>
    </Page>
  );
}
