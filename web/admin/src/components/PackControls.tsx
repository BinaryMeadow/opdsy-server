import type { UseMutationResult } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useState } from 'react';
import styles from '../styles/ui.module.css';
import { ConfirmDialog } from './ConfirmDialog';
import { Status } from './Feedback';
import { Icon } from './Icon';

interface PackControlsProps {
  packId: string;
  installed: boolean;
  remove: UseMutationResult<unknown, Error, string>;
  removeDisabled: boolean;
  installDisabled: boolean;
  onInstall: () => void;
  labels: {
    install: string;
    remove: string;
    removeTitle: string;
    removeMessage: string;
    installed: string;
    notInstalled: string;
  };
}

export function PackControls({
  packId,
  installed,
  remove,
  removeDisabled,
  installDisabled,
  onInstall,
  labels,
}: PackControlsProps): ReactNode {
  const [confirming, setConfirming] = useState(false);
  const close = (): void => {
    setConfirming(false);
  };
  return (
    <>
      <div className={styles.row}>
        {installed ? (
          <button
            type="button"
            className={styles.danger}
            disabled={removeDisabled}
            onClick={() => {
              setConfirming(true);
            }}
          >
            <Icon name="trash" size={18} />
            {labels.remove}
          </button>
        ) : (
          <button
            type="button"
            className={styles.primary}
            disabled={installDisabled}
            onClick={onInstall}
          >
            <Icon name="download" size={18} />
            {labels.install}
          </button>
        )}
        <Status
          message={installed ? labels.installed : labels.notInstalled}
          tone={installed ? 'success' : 'neutral'}
        />
      </div>
      <ConfirmDialog
        open={confirming}
        title={labels.removeTitle}
        message={labels.removeMessage}
        confirmLabel={labels.remove}
        destructive
        busy={remove.isPending}
        onCancel={close}
        onConfirm={() => {
          remove.mutate(packId, { onSettled: close });
        }}
      />
    </>
  );
}
