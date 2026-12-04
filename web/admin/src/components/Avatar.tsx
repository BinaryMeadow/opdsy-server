import type { ReactNode } from 'react';
import { AVATAR_ART, isAvatarId } from './avatarArt';
import styles from './Avatar.module.css';

interface AvatarProps {
  avatar: string | null | undefined;
  name: string;
  className?: string | undefined;
}

export function Avatar({ avatar, name, className }: AvatarProps): ReactNode {
  const classes = [styles.root, className].filter(Boolean).join(' ');
  return (
    <span
      className={classes}
      aria-hidden="true"
      data-avatar={avatar ?? ''}
      data-initial={isAvatarId(avatar) ? undefined : name.slice(0, 1).toUpperCase()}
    >
      {isAvatarId(avatar) ? (
        <svg className={styles.art} viewBox="0 0 64 64" focusable="false">
          {AVATAR_ART[avatar]}
        </svg>
      ) : null}
    </span>
  );
}
