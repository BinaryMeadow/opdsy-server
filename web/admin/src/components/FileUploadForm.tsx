import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import styles from '../styles/ui.module.css';
import { ErrorMessage } from './Feedback';
import type { IconName } from './Icon';
import { Icon } from './Icon';

interface FileUploadFormProps {
  accept: string;
  icon: IconName;
  chooseLabel: string;
  hint: string;
  submitLabel: string;
  busy: boolean;
  error: Error | null;
  onSubmit: (file: File) => void;
  intro?: ReactNode;
  actions?: ReactNode;
  children?: ReactNode;
}

export function FileUploadForm({
  accept,
  icon,
  chooseLabel,
  hint,
  submitLabel,
  busy,
  error,
  onSubmit,
  intro,
  actions,
  children,
}: FileUploadFormProps): ReactNode {
  const inputId = useId();
  const [file, setFile] = useState<File | null>(null);
  return (
    <form
      className={styles.stack}
      onSubmit={(event) => {
        event.preventDefault();
        if (file !== null) {
          onSubmit(file);
        }
      }}
    >
      {intro}
      {error === null ? null : <ErrorMessage error={error} />}
      <div className={styles.field}>
        <label className={styles.label} htmlFor={inputId}>
          <Icon name={icon} size={18} />
          {chooseLabel}
        </label>
        <input
          id={inputId}
          type="file"
          accept={accept}
          aria-describedby={`${inputId}-hint`}
          onChange={(event) => {
            setFile(event.target.files?.[0] ?? null);
          }}
        />
        <span id={`${inputId}-hint`} className={styles.hint}>
          {hint}
        </span>
      </div>
      <div className={styles.row}>
        <button type="submit" className={styles.primary} disabled={file === null || busy}>
          <Icon name="upload" size={18} />
          {submitLabel}
        </button>
        {actions}
      </div>
      {children}
    </form>
  );
}
