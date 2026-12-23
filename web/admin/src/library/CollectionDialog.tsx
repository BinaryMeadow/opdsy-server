import type { ReactNode } from 'react';
import { useId } from 'react';
import dialogStyles from '../components/ConfirmDialog.module.css';
import { useModal } from '../hooks/useModal';

/** A modal dialog that renders its body only while open, so state resets each time. */
export function CollectionDialog({
  open,
  onClose,
  children,
}: {
  open: boolean;
  onClose: () => void;
  children: (titleId: string) => ReactNode;
}): ReactNode {
  const ref = useModal(open);
  const titleId = useId();
  return (
    <dialog
      ref={ref}
      className={dialogStyles.dialog}
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault();
        onClose();
      }}
    >
      {open ? children(titleId) : null}
    </dialog>
  );
}
