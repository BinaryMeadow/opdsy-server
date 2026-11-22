import type { UseMutationResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useState } from 'react';
import styles from '../styles/ui.module.css';
import { ConfirmDialog } from './ConfirmDialog';
import { ErrorMessage } from './Feedback';
import { Icon } from './Icon';

interface DeleteSectionProps<TId> {
  mutation: UseMutationResult<unknown, Error, TId>;
  target: TId;
  description: string;
  label: string;
  title: string;
  message: string;
  onDeleted: () => void;
}

export function DeleteSection<TId>({
  mutation,
  target,
  description,
  label,
  title,
  message,
  onDeleted,
}: DeleteSectionProps<TId>): ReactNode {
  const [open, setOpen] = useState(false);
  return (
    <>
      {mutation.isError ? <ErrorMessage error={mutation.error} /> : null}
      <p className={styles.muted}>{description}</p>
      <div>
        <button
          type="button"
          className={styles.danger}
          onClick={() => {
            setOpen(true);
          }}
        >
          <Icon name="trash" size={18} />
          {label}
        </button>
      </div>
      <ConfirmDialog
        open={open}
        destructive
        busy={mutation.isPending}
        title={title}
        message={message}
        confirmLabel={label}
        onCancel={() => {
          setOpen(false);
        }}
        onConfirm={() => {
          mutation.mutate(target, {
            onSuccess: () => {
              setOpen(false);
              onDeleted();
            },
            onError: () => {
              setOpen(false);
            },
          });
        }}
      />
    </>
  );
}
