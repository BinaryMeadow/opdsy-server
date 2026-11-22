import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import type { CollectionDetail } from '../api/collections';
import { useAdminCollection, useCollectionAction } from '../api/collections';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Icon } from '../components/Icon';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { CollectionAddBooks } from './CollectionAddBooks';
import { CollectionForm } from './CollectionForm';
import { CollectionItems } from './CollectionItems';

function Members({ collection }: { collection: CollectionDetail }): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  const [status, setStatus] = useState<string | null>(null);
  return (
    <Card title={t('collections.members')} icon="list">
      <p className={styles.muted}>{t('collections.reorderHint')}</p>
      {action.isError ? <ErrorMessage error={action.error} /> : null}
      <Status tone="success" message={status} />
      {collection.items.length === 0 ? (
        <EmptyState
          icon="book"
          title={t('collections.noItemsTitle')}
          message={t('collections.noItemsMessage')}
        />
      ) : (
        <CollectionItems
          items={collection.items}
          busy={action.isPending}
          onReorder={(items, moved) => {
            const position = items.indexOf(moved) + 1;
            action.mutate(
              {
                kind: 'reorder',
                id: collection.id,
                publicationIds: items.map((item) => item.publicationId),
              },
              {
                onSuccess: () => {
                  setStatus(t('collections.moved', { title: moved.title, position }));
                },
              },
            );
          }}
          onRemove={(item) => {
            action.mutate(
              { kind: 'remove', id: collection.id, publicationId: item.publicationId },
              {
                onSuccess: () => {
                  setStatus(t('collections.removed', { name: item.title }));
                },
              },
            );
          }}
        />
      )}
    </Card>
  );
}

function Settings({ collection }: { collection: CollectionDetail }): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const update = useCollectionAction();
  const remove = useCollectionAction();
  const [confirming, setConfirming] = useState(false);
  return (
    <>
      <Card title={t('collections.details')} icon="edit">
        <CollectionForm
          initial={{ name: collection.name, description: collection.description }}
          busy={update.isPending}
          error={update.isError ? update.error : null}
          submitLabel={t('collections.save')}
          status={update.isSuccess ? t('collections.saved') : null}
          onSubmit={(request) => {
            update.mutate({ kind: 'update', id: collection.id, request });
          }}
        />
      </Card>
      <Card title={t('collections.dangerZone')} icon="trash">
        <p className={styles.muted}>{t('collections.deleteMessage')}</p>
        {remove.isError ? <ErrorMessage error={remove.error} /> : null}
        <div className={styles.row}>
          <button
            type="button"
            className={styles.danger}
            onClick={() => {
              setConfirming(true);
            }}
          >
            <Icon name="trash" size={18} />
            {t('collections.delete')}
          </button>
        </div>
      </Card>
      <ConfirmDialog
        open={confirming}
        title={t('collections.deleteTitle', { name: collection.name })}
        message={t('collections.deleteMessage')}
        confirmLabel={t('collections.delete')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          setConfirming(false);
          remove.mutate(
            { kind: 'delete', id: collection.id },
            {
              onSuccess: () => {
                void navigate('/collections', { state: { deleted: true } });
              },
            },
          );
        }}
      />
    </>
  );
}

export function CollectionAdminPage(): ReactNode {
  const { t } = useTranslation();
  const { id } = useParams();
  const collection = useAdminCollection(Number(id));
  const name = collection.data?.name ?? t('collections.title');
  return (
    <Page
      icon="collection"
      title={name}
      description={collection.data?.description ?? t('collections.detailDescription')}
      actions={
        <>
          <Link className={styles.button} to="/collections">
            <Icon name="arrow-left" size={18} className={styles.flip} />
            {t('collections.back')}
          </Link>
          <a className={styles.button} href={`/library/collections/${String(id)}`}>
            <Icon name="open" size={18} />
            {t('collections.viewInLibrary')}
          </a>
        </>
      }
    >
      <QueryState query={collection}>
        {(detail) => (
          <>
            <Members collection={detail} />
            <CollectionAddBooks collection={detail} />
            <Settings collection={detail} />
          </>
        )}
      </QueryState>
    </Page>
  );
}
