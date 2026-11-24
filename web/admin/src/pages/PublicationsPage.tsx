import type { ReactNode } from 'react';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useLocation, useSearchParams } from 'react-router';
import { useLibraries } from '../api/libraries';
import { PUBLICATIONS_PAGE_SIZE as PAGE_SIZE, usePublications } from '../api/publications';
import type { PublicationListItem, PublicationSort, PublicationStatusFilter } from '../api/types';
import { Field } from '../components/Field';
import { QueryState, Status } from '../components/Feedback';
import { formatDateTime, formatNumber } from '../components/format';
import { LibraryPicker } from '../components/LibraryPicker';
import { Page } from '../components/Page';
import { Pager } from '../components/Pager';
import { useDebounced } from '../hooks/useDebounced';
import styles from '../styles/ui.module.css';
import formStyles from './forms.module.css';
import { TableWrap } from '../components/TableWrap';
import { OptionSelect, pick, SORTS, STATUS_FILTERS } from './PublicationFilters';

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
                  {item.hasSuggestion ? (
                    <Link to="/metadata" className={styles.badgeWarning}>
                      {t('publications.suggestion')}
                    </Link>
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

function positive(value: string | null): number | null {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : null;
}

type ParamChange = Readonly<Record<string, string | null>>;

function usePublicationParams(): {
  query: string;
  libraryId: number | null;
  status: PublicationStatusFilter;
  sort: PublicationSort;
  skip: number;
  update: (change: ParamChange) => void;
  setParams: ReturnType<typeof useSearchParams>[1];
} {
  const [params, setParams] = useSearchParams();
  const update = (change: ParamChange): void => {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(change)) {
          if (value === null || value === '') {
            next.delete(key);
          } else {
            next.set(key, value);
          }
        }
        return next;
      },
      { replace: true },
    );
  };
  return {
    query: params.get('q') ?? '',
    libraryId: positive(params.get('library')),
    status: pick(STATUS_FILTERS, params.get('status')),
    sort: pick(SORTS, params.get('sort')),
    skip: (positive(params.get('page')) ?? 1) * PAGE_SIZE - PAGE_SIZE,
    update,
    setParams,
  };
}

interface SearchBarProps {
  query: string;
  libraryId: number | null;
  status: PublicationStatusFilter;
  sort: PublicationSort;
  update: (change: ParamChange) => void;
}

function SearchBar({ query, libraryId, status, sort, update }: SearchBarProps): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  return (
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
              update({ q: event.target.value, page: null });
            }}
          />
        )}
      </Field>
      <LibraryPicker
        allowAll
        libraries={libraries.data ?? []}
        value={libraryId}
        onChange={(id) => {
          update({ library: id === null ? null : String(id), page: null });
        }}
      />
      <OptionSelect
        label={t('publications.statusFilter')}
        value={status}
        values={STATUS_FILTERS}
        labelKey="publications.statuses"
        onChange={(value) => {
          update({ status: value, page: null });
        }}
      />
      <OptionSelect
        label={t('publications.sort')}
        value={sort}
        values={SORTS}
        labelKey="publications.sorts"
        onChange={(value) => {
          update({ sort: value, page: null });
        }}
      />
    </div>
  );
}

export function PublicationsPage(): ReactNode {
  const { t } = useTranslation();
  const location = useLocation();
  const deleted = (location.state as { deleted?: boolean } | null)?.deleted === true;
  const { query, libraryId, status, sort, skip, update, setParams } = usePublicationParams();
  const setSkip = (value: number): void => {
    const page = Math.floor(value / PAGE_SIZE) + 1;
    update({ page: page <= 1 ? null : String(page) });
  };
  const debounced = useDebounced(query.trim(), 300);
  const publications = usePublications(debounced, libraryId, skip, { status, sort });
  const total = publications.data?.total;
  const overshoot =
    total !== undefined && total > 0 && skip >= total && !publications.isPlaceholderData;
  useEffect(() => {
    if (overshoot) {
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          next.set('page', String(Math.ceil(total / PAGE_SIZE)));
          return next;
        },
        { replace: true },
      );
    }
  }, [overshoot, total, setParams]);
  return (
    <Page
      icon="publications"
      title={t('publications.title')}
      description={t('publications.description')}
    >
      <Status tone="success" message={deleted ? t('publication.deleted') : null} />
      <SearchBar query={query} libraryId={libraryId} status={status} sort={sort} update={update} />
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
