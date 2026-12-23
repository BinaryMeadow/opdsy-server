import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useCollectionAction } from './collectionsApi';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage } from '../components/Feedback';

export function DeleteCollection({
  collection,
  onClose,
  onDeleted,
}: {
  collection: { id: number; name: string; count: number } | null;
  onClose: () => void;
  onDeleted?: () => void;
}): ReactNode {
  const { t } = useTranslation();
  const action = useCollectionAction();
  return (
    <ConfirmDialog
      open={collection !== null}
      title={t('library.collections.deleteTitle', { name: collection?.name ?? '' })}
      message={
        collection?.count
          ? t('library.collections.deleteMessage', { count: collection.count })
          : t('library.collections.deleteEmptyMessage')
      }
      confirmLabel={t('library.collections.delete')}
      destructive
      busy={action.isPending}
      onCancel={() => {
        action.reset();
        onClose();
      }}
      onConfirm={() => {
        if (collection === null) {
          return;
        }
        action.mutate(
          { kind: 'delete', id: collection.id },
          {
            onSuccess: () => {
              onClose();
              onDeleted?.();
            },
          },
        );
      }}
    >
      {action.isError ? <ErrorMessage error={action.error} /> : null}
    </ConfirmDialog>
  );
}
