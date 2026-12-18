import type { FormEvent, ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useLocation } from 'react-router';
import type { CollectionSummary } from '../api/collections';
import { useAdminCollections, useCollectionAction } from '../api/collections';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { formatDateTime, formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import { Card, Page } from '../components/Page';
import { Pager } from '../components/Pager';
import { TableWrap } from '../components/TableWrap';
import styles from '../styles/ui.module.css';
import pageStyles from './CollectionsAdminPage.module.css';
import formStyles from './forms.module.css';
import { CollectionForm } from './CollectionForm';

const TAKE = 50;

function CreateCollection(): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  const [created, setCreated] = useState<string | null>(null);
  return (
    <CollectionForm
      key={created ?? ''}
      busy={action.isPending}
      error={action.isError ? action.error : null}
      submitLabel={t('collections.create')}
      status={created === null ? null : t('collections.created', { name: created })}
      onSubmit={(request) => {
        action.mutate(
          { kind: 'create', request },
          {
            onSuccess: () => {
              setCreated(request.name);
            },
          },
        );
      }}
    />
  );
}

interface RowProps {
  item: CollectionSummary;
  onDelete: (item: CollectionSummary) => void;
}

function CollectionRow({ item, onDelete }: RowProps): ReactNode {
  const { t } = useTranslation();
  return (
    <tr>
      <td>
        <Link to={`/collections/${String(item.id)}`}>{item.name}</Link>
        {item.description === null ? null : (
          <p className={pageStyles.description} title={item.description}>
            {item.description}
          </p>
        )}
      </td>
      <td>{formatNumber(item.itemCount)}</td>
      <td>{formatDateTime(item.updatedAt)}</td>
      <td>
        <button
          type="button"
          className={styles.ghost}
          aria-label={t('collections.deleteNamed', { name: item.name })}
          onClick={() => {
            onDelete(item);
          }}
        >
          <Icon name="trash" size={18} />
        </button>
      </td>
    </tr>
  );
}

function SearchField({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  const { t } = useTranslation();
  const [draft, setDraft] = useState(value);
  const submit = (event: FormEvent): void => {
    event.preventDefault();
    onChange(draft.trim());
  };
  return (
    <form className={formStyles.narrowForm} role="search" onSubmit={submit}>
      <Field label={t('collections.search')}>
        {({ id, describedBy }) => (
          <input
            id={id}
            type="search"
            className={styles.input}
            aria-describedby={describedBy}
            value={draft}
            onChange={(event) => {
              setDraft(event.target.value);
              if (event.target.value === '') {
                onChange('');
              }
            }}
          />
        )}
      </Field>
    </form>
  );
}

export function CollectionsAdminPage(): ReactNode {
  const { t } = useTranslation();
  const [query, setQuery] = useState('');
  const [skip, setSkip] = useState(0);
  const location = useLocation();
  const arrivedAfterDelete = (location.state as { deleted?: boolean } | null)?.deleted === true;
  const [pending, setPending] = useState<CollectionSummary | null>(null);
  const collections = useAdminCollections(query, skip, TAKE);
  const action = useCollectionAction();
  return (
    <Page
      icon="collection"
      title={t('collections.title')}
      description={t('collections.description')}
    >
      <Card title={t('collections.list')} icon="collection">
        <SearchField
          value={query}
          onChange={(value) => {
            setQuery(value);
            setSkip(0);
          }}
        />
        {action.isError ? <ErrorMessage error={action.error} /> : null}
        <Status
          tone="success"
          message={action.isSuccess || arrivedAfterDelete ? t('collections.deleted') : null}
        />
        <QueryState query={collections}>
          {(page) =>
            page.items.length === 0 ? (
              <EmptyState
                icon="collection"
                title={t('collections.emptyTitle')}
                message={t('collections.emptyMessage')}
              />
            ) : (
              <>
                <TableWrap label={t('collections.list')}>
                  <table className={styles.table}>
                    <caption className={styles.visuallyHidden}>{t('collections.list')}</caption>
                    <thead>
                      <tr>
                        <th scope="col">{t('collections.name')}</th>
                        <th scope="col">{t('collections.items')}</th>
                        <th scope="col">{t('collections.updated')}</th>
                        <th scope="col">
                          <span className={styles.visuallyHidden}>{t('collections.actions')}</span>
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {page.items.map((item) => (
                        <CollectionRow key={item.id} item={item} onDelete={setPending} />
                      ))}
                    </tbody>
                  </table>
                </TableWrap>
                <Pager total={page.total} skip={skip} take={TAKE} onChange={setSkip} />
              </>
            )
          }
        </QueryState>
      </Card>
      <Card title={t('collections.add')} icon="plus">
        <CreateCollection />
      </Card>
      <ConfirmDialog
        open={pending !== null}
        title={t('collections.deleteTitle', { name: pending?.name ?? '' })}
        message={t('collections.deleteMessage')}
        confirmLabel={t('collections.delete')}
        destructive
        busy={action.isPending}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={() => {
          if (pending !== null) {
            action.mutate({ kind: 'delete', id: pending.id });
          }
          setPending(null);
        }}
      />
    </Page>
  );
}
