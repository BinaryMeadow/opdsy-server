import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { PublicationSort, PublicationStatusFilter } from '../api/types';
import { Field } from '../components/Field';
import styles from '../styles/ui.module.css';

type Options<T extends string> = readonly [T, ...T[]];

export const STATUS_FILTERS: Options<PublicationStatusFilter> = [
  '',
  'suggested',
  'edited',
  'not-edited',
  'unavailable',
];

export const SORTS: Options<PublicationSort> = ['', 'title-desc', 'author', 'added', 'modified'];

interface OptionSelectProps<T extends string> {
  label: string;
  value: T;
  values: Options<T>;
  labelKey: string;
  onChange: (value: T) => void;
}

export function OptionSelect<T extends string>({
  label,
  value,
  values,
  labelKey,
  onChange,
}: OptionSelectProps<T>): ReactNode {
  const { t } = useTranslation();
  return (
    <Field label={label}>
      {({ id, describedBy }) => (
        <select
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          value={value}
          onChange={(event) => {
            onChange(pick(values, event.target.value));
          }}
        >
          {values.map((option) => {
            const suffix: string = option === '' ? 'default' : option;
            return (
              <option key={option} value={option}>
                {t(`${labelKey}.${suffix}`)}
              </option>
            );
          })}
        </select>
      )}
    </Field>
  );
}

export function pick<T extends string>(values: Options<T>, value: string | null): T {
  return values.find((option) => option === value) ?? values[0];
}
