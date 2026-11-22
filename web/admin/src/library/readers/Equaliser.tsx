import type { ReactNode } from 'react';
import { cx } from '../../components/format';
import styles from './audio.module.css';

export function Equaliser({ active, large }: { active: boolean; large?: boolean }): ReactNode {
  return (
    <span
      className={cx(styles.eq, active && styles.eqOn, large === true && styles.eqLarge)}
      aria-hidden="true"
    >
      <span />
      <span />
      <span />
      <span />
    </span>
  );
}
