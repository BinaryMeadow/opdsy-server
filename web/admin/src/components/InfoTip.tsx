import type { ReactNode, RefObject } from 'react';
import { useCallback, useId, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDismiss } from '../hooks/useDismiss';
import { Icon } from './Icon';
import styles from './InfoTip.module.css';

const EDGE = 16;

function useKeepOnScreen(open: boolean): RefObject<HTMLSpanElement | null> {
  const panel = useRef<HTMLSpanElement>(null);
  useLayoutEffect(() => {
    const element = panel.current;
    if (!open || element === null) {
      return;
    }
    element.style.removeProperty('--info-shift');
    const rect = element.getBoundingClientRect();
    const width = document.documentElement.clientWidth;
    const shift = Math.max(EDGE - rect.left, Math.min(0, width - EDGE - rect.right));
    element.style.setProperty('--info-shift', `${String(shift)}px`);
  }, [open]);
  return panel;
}

interface InfoTipProps {
  label: string;
  children: ReactNode;
}

export function InfoTip({ label, children }: InfoTipProps): ReactNode {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLSpanElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const id = useId();
  const close = useCallback((refocus: boolean) => {
    setOpen(false);
    if (refocus) {
      trigger.current?.focus();
    }
  }, []);
  useDismiss(open, close, root);
  const panel = useKeepOnScreen(open);
  return (
    <span ref={root} className={styles.root}>
      <button
        ref={trigger}
        type="button"
        className={styles.trigger}
        aria-label={t('info.more', { name: label })}
        aria-expanded={open}
        aria-controls={id}
        onClick={() => {
          setOpen((value) => !value);
        }}
      >
        <Icon name="info" size={16} />
      </button>
      <span ref={panel} id={id} role="note" className={styles.panel} hidden={!open}>
        {children}
      </span>
    </span>
  );
}
