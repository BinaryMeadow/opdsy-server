import type { ReactNode } from 'react';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from './format';
import styles from '../styles/ui.module.css';
import { Icon } from './Icon';

async function writeClipboard(value: string): Promise<void> {
  if (window.isSecureContext && 'clipboard' in navigator) {
    const copied = await navigator.clipboard.writeText(value).then(
      () => true,
      () => false,
    );
    if (copied) {
      return;
    }
  }
  const field = document.createElement('textarea');
  field.value = value;
  field.setAttribute('readonly', '');
  field.style.position = 'fixed';
  field.style.top = '0';
  field.style.left = '0';
  field.style.opacity = '0';
  const active = document.activeElement;
  document.body.append(field);
  field.focus();
  field.select();
  field.setSelectionRange(0, value.length);
  try {
    const legacy = document as { execCommand?: (command: string) => boolean };
    if (legacy.execCommand?.call(document, 'copy') !== true) {
      throw new Error('Copy command was rejected');
    }
  } finally {
    field.remove();
    if (active instanceof HTMLElement) {
      active.focus();
    }
  }
}

interface CopyButtonProps {
  value: string;
  label: string;
}

export function CopyButton({ value, label }: CopyButtonProps): ReactNode {
  const { t } = useTranslation();
  const [state, setState] = useState<'idle' | 'copied' | 'failed'>('idle');
  useEffect(() => {
    if (state === 'idle') {
      return undefined;
    }
    const timer = window.setTimeout(() => {
      setState('idle');
    }, 2500);
    return () => {
      window.clearTimeout(timer);
    };
  }, [state]);
  const copy = async (): Promise<void> => {
    try {
      await writeClipboard(value);
      setState('copied');
    } catch {
      setState('failed');
    }
  };
  return (
    <span className={styles.row}>
      <button
        type="button"
        className={styles.button}
        aria-label={label}
        onClick={() => {
          void copy();
        }}
      >
        <Icon name="copy" size={18} />
        {t('common.copy')}
      </button>
      <span
        role="status"
        className={cx(
          styles.caption,
          state === 'copied' && styles.statusSuccess,
          state === 'failed' && styles.statusDanger,
        )}
      >
        {state === 'copied' ? t('common.copied') : null}
        {state === 'failed' ? t('common.copyFailed') : null}
      </span>
    </span>
  );
}
