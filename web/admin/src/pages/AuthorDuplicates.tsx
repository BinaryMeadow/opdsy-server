import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { AuthorDuplicateGroup } from '../api/duplicates';
import { useAuthorDuplicates, useMergeAuthors } from '../api/duplicates';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Card } from '../components/Page';
import { Pager } from '../components/Pager';
import styles from '../styles/ui.module.css';
import local from './authorDuplicates.module.css';

const TAKE = 25;

interface GroupProps {
  group: AuthorDuplicateGroup;
  busy: boolean;
  onMerge: (group: AuthorDuplicateGroup, name: string) => void;
}

export function AuthorGroup({ group, busy, onMerge }: GroupProps): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const [chosen, setChosen] = useState(group.suggested);
  return (
    <Card title={group.suggested} icon="duplicate" headingLevel={3}>
      <fieldset className={local.options}>
        <legend className={styles.label}>{t('duplicates.authors.keep')}</legend>
        {group.variants.map((variant) => (
          <label key={variant.id} className={local.option}>
            <input
              type="radio"
              name={name}
              value={variant.name}
              checked={chosen === variant.name}
              disabled={busy}
              onChange={() => {
                setChosen(variant.name);
              }}
            />
            <span className={styles.label}>{variant.name}</span>
            <Link
              className={styles.caption}
              to={`/publications?${new URLSearchParams({ q: variant.name }).toString()}`}
            >
              {t('duplicates.authors.books', { count: variant.publications })}
            </Link>
            {variant.name === group.suggested ? (
              <span className={styles.badgeAccent}>{t('duplicates.authors.suggested')}</span>
            ) : null}
          </label>
        ))}
      </fieldset>
      <p className={styles.hint}>{t('duplicates.authors.mergeHint', { name: chosen })}</p>
      <div>
        <button
          type="button"
          className={styles.primary}
          disabled={busy}
          onClick={() => {
            onMerge(group, chosen);
          }}
        >
          {t('duplicates.authors.merge', { name: chosen })}
        </button>
      </div>
    </Card>
  );
}

export function AuthorDuplicates(): ReactNode {
  const { t } = useTranslation();
  const [skip, setSkip] = useState(0);
  const groups = useAuthorDuplicates(skip, TAKE);
  const merge = useMergeAuthors();
  return (
    <>
      {merge.isError ? <ErrorMessage error={merge.error} /> : null}
      <Status
        tone="success"
        message={
          merge.isSuccess
            ? t('duplicates.authors.merged', { count: merge.data.publications })
            : null
        }
      />
      <QueryState query={groups}>
        {(page) =>
          page.items.length === 0 ? (
            <EmptyState
              icon="duplicate"
              title={t('duplicates.authors.emptyTitle')}
              message={t('duplicates.authors.emptyMessage')}
            />
          ) : (
            <>
              {page.items.map((group) => (
                <AuthorGroup
                  key={group.key}
                  group={group}
                  busy={merge.isPending}
                  onMerge={(value, name) => {
                    merge.mutate({ contributorIds: value.variants.map((v) => v.id), name });
                  }}
                />
              ))}
              <Pager total={page.total} skip={skip} take={TAKE} onChange={setSkip} />
            </>
          )
        }
      </QueryState>
    </>
  );
}
