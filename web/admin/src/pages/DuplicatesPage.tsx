import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { DuplicateFile, DuplicateGroup, DuplicateKind } from '../api/duplicates';
import { useDeleteDuplicate, useDuplicates } from '../api/duplicates';
import { AuthorDuplicates } from './AuthorDuplicates';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatBytes } from '../components/format';
import { Icon } from '../components/Icon';
import { Card, Page } from '../components/Page';
import { Pager } from '../components/Pager';
import { TableWrap } from '../components/TableWrap';
import { formatLabel } from '../library/formats';
import styles from '../styles/ui.module.css';

type DuplicateTab = DuplicateKind | 'authors';

const KINDS: readonly DuplicateTab[] = ['exact', 'likely', 'authors'];
const TAKE = 25;

interface GroupProps {
  group: DuplicateGroup;
  onDelete: (file: DuplicateFile) => void;
}

function FileRow({ file, onDelete }: { file: DuplicateFile; onDelete: GroupProps['onDelete'] }) {
  const { t } = useTranslation();
  return (
    <tr>
      <td>
        <span className={styles.code}>{file.relativePath}</span>
        {file.publicationId === null ? null : (
          <span className={styles.caption}>
            <Link to={`/publications/${String(file.publicationId)}`}>
              {file.publicationTitle ?? t('duplicates.publication')}
            </Link>
          </span>
        )}
      </td>
      <td>{file.libraryName}</td>
      <td>{formatLabel(file.mediaType)}</td>
      <td>{formatBytes(file.length)}</td>
      <td>
        <button
          type="button"
          className={styles.ghost}
          disabled={!file.canDelete}
          title={file.canDelete ? undefined : t('duplicates.cannotDelete')}
          aria-label={t('duplicates.deleteFile', { path: file.relativePath })}
          onClick={() => {
            onDelete(file);
          }}
        >
          <Icon name="trash" size={18} />
        </button>
      </td>
    </tr>
  );
}

function Group({ group, onDelete }: GroupProps): ReactNode {
  const { t } = useTranslation();
  const title = group.title ?? group.files[0]?.relativePath ?? group.key;
  return (
    <Card
      title={title}
      icon="duplicate"
      headingLevel={3}
      actions={
        <span className={group.kind === 'Exact' ? styles.badgeWarning : styles.badgeAccent}>
          {t(`duplicates.kinds.${group.kind}`)}
        </span>
      }
    >
      <p className={styles.muted}>
        {t('duplicates.groupSummary', {
          count: group.files.length,
          size: formatBytes(group.totalBytes),
        })}
        {group.author === null ? null : ` · ${group.author}`}
      </p>
      <TableWrap label={title}>
        <table className={styles.table}>
          <caption className={styles.visuallyHidden}>{title}</caption>
          <thead>
            <tr>
              <th scope="col">{t('duplicates.path')}</th>
              <th scope="col">{t('duplicates.library')}</th>
              <th scope="col">{t('duplicates.format')}</th>
              <th scope="col">{t('duplicates.size')}</th>
              <th scope="col">
                <span className={styles.visuallyHidden}>{t('duplicates.actions')}</span>
              </th>
            </tr>
          </thead>
          <tbody>
            {group.files.map((file) => (
              <FileRow key={file.id} file={file} onDelete={onDelete} />
            ))}
          </tbody>
        </table>
      </TableWrap>
    </Card>
  );
}

function KindTabs({ kind, onChange }: { kind: DuplicateTab; onChange: (k: DuplicateTab) => void }) {
  const { t } = useTranslation();
  return (
    <div className={styles.tabs} role="group" aria-label={t('duplicates.kind')}>
      {KINDS.map((item) => (
        <button
          key={item}
          type="button"
          className={styles.tab}
          aria-pressed={kind === item}
          onClick={() => {
            onChange(item);
          }}
        >
          {t(`duplicates.tabs.${item}`)}
        </button>
      ))}
    </div>
  );
}

export function DuplicatesPage(): ReactNode {
  const { t } = useTranslation();
  const [kind, setKind] = useState<DuplicateTab>('exact');
  const [skip, setSkip] = useState(0);
  const [pending, setPending] = useState<DuplicateFile | null>(null);
  const groups = useDuplicates(kind === 'authors' ? 'exact' : kind, skip, TAKE, kind !== 'authors');
  const remove = useDeleteDuplicate();
  return (
    <Page icon="duplicate" title={t('duplicates.title')} description={t('duplicates.description')}>
      <div className={styles.stack}>
        <KindTabs
          kind={kind}
          onChange={(value) => {
            setKind(value);
            setSkip(0);
          }}
        />
        <p className={styles.muted}>{t(`duplicates.explain.${kind}`)}</p>
        {remove.isError ? <ErrorMessage error={remove.error} /> : null}
        <Status tone="success" message={remove.isSuccess ? t('duplicates.deleted') : null} />
      </div>
      {kind === 'authors' ? (
        <AuthorDuplicates />
      ) : (
        <QueryState query={groups}>
          {(page) =>
            page.items.length === 0 ? (
              <EmptyState
                icon="duplicate"
                title={t('duplicates.emptyTitle')}
                message={t('duplicates.emptyMessage')}
              />
            ) : (
              <>
                {page.items.map((group) => (
                  <Group key={group.key} group={group} onDelete={setPending} />
                ))}
                <Pager total={page.total} skip={skip} take={TAKE} onChange={setSkip} />
              </>
            )
          }
        </QueryState>
      )}
      <ConfirmDialog
        open={pending !== null}
        title={t('duplicates.deleteTitle')}
        message={t('duplicates.deleteMessage', { path: pending?.relativePath ?? '' })}
        confirmLabel={t('duplicates.delete')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setPending(null);
        }}
        onConfirm={() => {
          if (pending !== null) {
            remove.mutate(pending.id);
          }
          setPending(null);
        }}
      />
    </Page>
  );
}
