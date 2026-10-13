import type { ReactNode } from 'react';
import { useMemo } from 'react';
import { encodeQr } from '../qr/encoder';
import styles from './QrCode.module.css';

const QUIET_ZONE = 4;

interface QrCodeProps {
  value: string;
  label: string;
}

export function QrCode({ value, label }: QrCodeProps): ReactNode {
  const { path, extent } = useMemo(() => {
    const matrix = encodeQr(value);
    const commands: string[] = [];
    matrix.modules.forEach((row, y) => {
      row.forEach((dark, x) => {
        if (dark) {
          commands.push(`M${String(x + QUIET_ZONE)} ${String(y + QUIET_ZONE)}h1v1h-1z`);
        }
      });
    });
    return { path: commands.join(''), extent: matrix.size + QUIET_ZONE * 2 };
  }, [value]);
  return (
    <svg
      className={styles.qr}
      viewBox={`0 0 ${String(extent)} ${String(extent)}`}
      role="img"
      aria-label={label}
      shapeRendering="crispEdges"
      data-qr-value={value}
    >
      <rect className={styles.light} width={extent} height={extent} />
      <path className={styles.dark} d={path} />
    </svg>
  );
}
