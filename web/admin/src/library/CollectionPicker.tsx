import type { ReactNode } from 'react';
import { useEffect, useId, useLayoutEffect } from 'react';
import { useModal } from '../hooks/useModal';
import styles from './collectionPicker.module.css';
import { PickerBody } from './PickerBody';
import type { WebPublicationDetail } from './types';

const PHONE_QUERY = '(max-width: 640px)';
const POPOVER_WIDTH = 360;
const GAP = 8;
const MIN_POPOVER_HEIGHT = 240;

/** Places the dialog under its anchor on wide screens, or as a bottom sheet on phones. */
function place(dialog: HTMLDialogElement, anchor: HTMLElement): void {
  if (window.matchMedia(PHONE_QUERY).matches) {
    dialog.dataset.placement = 'sheet';
    return;
  }
  const rect = anchor.getBoundingClientRect();
  const width = Math.min(POPOVER_WIDTH, window.innerWidth - 2 * GAP);
  const left = Math.min(
    Math.max(GAP, rect.left),
    document.documentElement.clientWidth - width - GAP,
  );
  dialog.style.setProperty('--picker-top', `${String(rect.bottom + window.scrollY + GAP)}px`);
  dialog.style.setProperty('--picker-left', `${String(left + window.scrollX)}px`);
  dialog.style.setProperty('--picker-width', `${String(width)}px`);
  // Fit below the button where there is room; otherwise the page scrolls to the rest.
  const below = window.innerHeight - rect.bottom - 2 * GAP;
  dialog.style.setProperty('--picker-max', `${String(Math.max(MIN_POPOVER_HEIGHT, below))}px`);
  dialog.dataset.placement = 'popover';
}

/** Lets any reader add the book to, or remove it from, their own collections. */
export function CollectionPicker({
  detail,
  anchor,
  onClose,
}: {
  detail: WebPublicationDetail;
  anchor: HTMLElement | null;
  onClose: () => void;
}): ReactNode {
  const open = anchor !== null;
  const ref = useModal(open);
  const titleId = useId();
  useLayoutEffect(() => {
    if (ref.current !== null && anchor !== null) {
      place(ref.current, anchor);
    }
  }, [ref, anchor]);
  useEffect(() => {
    const dialog = ref.current;
    // A click on the dialog element itself lands on its backdrop.
    const backdrop = (event: MouseEvent): void => {
      if (event.target === dialog) {
        onClose();
      }
    };
    dialog?.addEventListener('click', backdrop);
    return () => {
      dialog?.removeEventListener('click', backdrop);
    };
  }, [ref, onClose]);
  return (
    <dialog
      ref={ref}
      className={styles.picker}
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault();
        onClose();
      }}
    >
      {open ? (
        <div className={styles.body}>
          <PickerBody detail={detail} titleId={titleId} onClose={onClose} />
        </div>
      ) : null}
    </dialog>
  );
}
