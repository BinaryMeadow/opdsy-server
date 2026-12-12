import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { useQueryClient } from '@tanstack/react-query';
import { useDeletePublication, usePublication } from '../api/publications';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage } from '../components/Feedback';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';

export function DeleteBook({
  publicationId,
  title,
  triggerClassName,
}: {
  publicationId: number;
  title: string;
  triggerClassName?: string | undefined;
}): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const client = useQueryClient();
  const publication = usePublication(publicationId);
  const remove = useDeletePublication();
  const [confirming, setConfirming] = useState(false);
  const canDelete = publication.data?.canDelete === true;
  return (
    <>
      <button
        type="button"
        className={triggerClassName ?? ui.danger}
        disabled={!canDelete || remove.isPending}
        title={publication.data && !canDelete ? t('publication.cannotDelete') : undefined}
        onClick={() => {
          setConfirming(true);
        }}
      >
        <Icon name="trash" size={18} />
        <span>{t('publication.delete')}</span>
      </button>
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <ConfirmDialog
        open={confirming}
        title={t('publication.deleteTitle', { title })}
        message={t('publication.deleteMessage')}
        confirmLabel={t('publication.delete')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          setConfirming(false);
          remove.mutate(publicationId, {
            onSuccess: () => {
              client.removeQueries({ queryKey: ['library', 'publication', publicationId] });
              void client.invalidateQueries({ queryKey: ['library'] });
              void navigate('/', { replace: true });
            },
          });
        }}
      />
    </>
  );
}
