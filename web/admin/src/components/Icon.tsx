import type { ReactNode } from 'react';
import { ADMIN_ICONS } from './adminIcons';
import { APP_ICONS } from './appIcons';
import { LIBRARY_ICONS } from './libraryIcons';

const ICONS = { ...APP_ICONS, ...ADMIN_ICONS, ...LIBRARY_ICONS };

export type IconName = keyof typeof ICONS;

export const ICON_NAMES = Object.keys(ICONS) as IconName[];

interface IconProps {
  name: IconName;
  size?: number;
  strokeWidth?: number;
  className?: string | undefined;
}

export function Icon({ name, size = 20, strokeWidth = 1.8, className }: IconProps): ReactNode {
  return (
    <svg
      className={className}
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={strokeWidth}
      strokeLinecap="round"
      strokeLinejoin="round"
      focusable="false"
      aria-hidden="true"
      data-icon={name}
    >
      {ICONS[name]}
    </svg>
  );
}
