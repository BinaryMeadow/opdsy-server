import type { ReactNode } from 'react';
import { cx } from '../../components/format';
import styles from './audio.module.css';

export function Equaliser({ active }: { active: boolean }): ReactNode {
  return (
    <span className={cx(styles.eq, active && styles.eqOn)} aria-hidden="true">
      <span />
      <span />
      <span />
      <span />
    </span>
  );
}
