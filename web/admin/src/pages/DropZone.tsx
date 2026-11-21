import type { ReactNode } from 'react';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { useDragEvents } from '../hooks/useDragEvents';
import styles from '../styles/ui.module.css';
import local from './UploadsPage.module.css';

interface DropZoneProps {
  busy: boolean;
  accept: readonly string[];
  onFiles: (files: File[]) => void;
}

export function DropZone({ busy, accept, onFiles }: DropZoneProps): ReactNode {
  const { t } = useTranslation();
  const input = useRef<HTMLInputElement>(null);
  const hintId = useId();
  const [over, setOver] = useState(false);
  const zone = useRef<HTMLElement>(null);
  useDragEvents(zone, {
    dragover: (event) => {
      event.preventDefault();
      setOver(true);
    },
    dragleave: () => {
      setOver(false);
    },
    drop: (event) => {
      event.preventDefault();
      setOver(false);
      onFiles([...(event.dataTransfer?.files ?? [])]);
    },
  });
  return (
    <section
      className={cx(local.zone, over && local.over)}
      ref={zone}
      aria-label={t('uploads.dropLabel')}
    >
      <span className={local.zoneIcon}>
        <Icon name="upload" size={32} strokeWidth={1.6} />
      </span>
      <p className={local.zoneTitle}>{t('uploads.dropTitle')}</p>
      <p id={hintId} className={styles.muted}>
        {accept.length === 0
          ? t('uploads.dropHintAny')
          : t('uploads.dropHint', { formats: accept.map((e) => e.toUpperCase()).join(', ') })}
      </p>
      <input
        ref={input}
        className={styles.visuallyHidden}
        type="file"
        multiple
        tabIndex={-1}
        aria-hidden="true"
        accept={accept.length === 0 ? undefined : accept.map((e) => `.${e}`).join(',')}
        onChange={(event) => {
          onFiles([...(event.target.files ?? [])]);
          event.target.value = '';
        }}
      />
      <button
        type="button"
        className={styles.primary}
        aria-describedby={hintId}
        onClick={() => input.current?.click()}
      >
        <Icon name="plus" size={18} />
        {busy ? t('uploads.chooseMore') : t('uploads.choose')}
      </button>
    </section>
  );
}
