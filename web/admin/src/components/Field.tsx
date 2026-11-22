import type { ReactNode } from 'react';
import { useId } from 'react';
import styles from '../styles/ui.module.css';
import { InfoTip } from './InfoTip';

interface FieldControlProps {
  id: string;
  describedBy: string | undefined;
  invalid: boolean;
}

interface FieldProps {
  label: string;
  hint?: string | undefined;
  error?: string | undefined;
  info?: string | undefined;
  children: (props: FieldControlProps) => ReactNode;
}

function LabelInfo({ label, info }: { label: string; info: string | undefined }): ReactNode {
  return info === undefined ? null : <InfoTip label={label}>{info}</InfoTip>;
}

export function Field({ label, hint, error, info, children }: FieldProps): ReactNode {
  const id = useId();
  const hintId = `${id}-hint`;
  const errorId = `${id}-error`;
  const describedBy =
    [hint === undefined ? null : hintId, error === undefined ? null : errorId]
      .filter((value) => value !== null)
      .join(' ') || undefined;
  return (
    <div className={styles.field}>
      <div className={styles.labelRow}>
        <label className={styles.label} htmlFor={id}>
          {label}
        </label>
        <LabelInfo label={label} info={info} />
      </div>
      {children({ id, describedBy, invalid: error !== undefined })}
      {hint === undefined ? null : (
        <span id={hintId} className={styles.hint}>
          {hint}
        </span>
      )}
      {error === undefined ? null : (
        <span id={errorId} className={styles.errorText}>
          {error}
        </span>
      )}
    </div>
  );
}

interface CheckboxProps {
  label: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
  disabled?: boolean;
  hint?: string;
  info?: string | undefined;
}

export function Checkbox({
  label,
  checked,
  onChange,
  disabled,
  hint,
  info,
}: CheckboxProps): ReactNode {
  const id = useId();
  return (
    <div className={styles.field}>
      <div className={styles.checkbox}>
        <input
          id={id}
          type="checkbox"
          checked={checked}
          disabled={disabled}
          aria-describedby={hint === undefined ? undefined : `${id}-hint`}
          onChange={(event) => {
            onChange(event.target.checked);
          }}
        />
        <label htmlFor={id}>{label}</label>
        <LabelInfo label={label} info={info} />
      </div>
      {hint === undefined ? null : (
        <span id={`${id}-hint`} className={styles.hint}>
          {hint}
        </span>
      )}
    </div>
  );
}

interface NullableTextFieldProps {
  label: string;
  hint?: string | undefined;
  info?: string | undefined;
  value: string | null;
  disabled?: boolean;
  onChange: (value: string | null) => void;
}

export function NullableTextField({
  label,
  hint,
  info,
  value,
  disabled,
  onChange,
}: NullableTextFieldProps): ReactNode {
  return (
    <Field label={label} hint={hint} info={info}>
      {({ id, describedBy }) => (
        <input
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          disabled={disabled}
          spellCheck={false}
          value={value ?? ''}
          onChange={(event) => {
            onChange(event.target.value === '' ? null : event.target.value);
          }}
        />
      )}
    </Field>
  );
}
