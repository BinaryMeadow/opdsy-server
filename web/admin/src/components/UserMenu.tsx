import type { ReactNode } from 'react';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { useSignOut } from '../api/session';
import type { Session } from '../api/types';
import { useDismiss } from '../hooks/useDismiss';
import { Avatar } from './Avatar';
import { Icon } from './Icon';
import styles from './UserMenu.module.css';

interface UserMenuProps {
  account: Session | undefined;
  admin: boolean;
}

export function UserMenu({ account, admin }: UserMenuProps): ReactNode {
  const { t } = useTranslation();
  const signOut = useSignOut();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const container = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const menuId = useId();
  const signInName = account?.userName ?? '';
  const name = account?.displayName ?? signInName;
  const avatar = account?.avatar;
  const role = admin ? t('users.roles.admin') : t('users.roles.reader');
  useDismiss(
    open,
    (refocus) => {
      setOpen(false);
      if (refocus) {
        trigger.current?.focus();
      }
    },
    container,
  );
  const leave = (switching: boolean): void => {
    setOpen(false);
    signOut.mutate(undefined, {
      onSettled: () => {
        if (switching) {
          void navigate('/sign-in', { replace: true });
        }
      },
    });
  };
  return (
    <div ref={container} className={styles.root}>
      <button
        ref={trigger}
        type="button"
        className={styles.trigger}
        aria-expanded={open}
        aria-controls={menuId}
        aria-label={t('shell.account', { name })}
        data-testid="user-menu"
        onClick={() => {
          setOpen(!open);
        }}
      >
        <Avatar avatar={avatar} name={name} />
        <span className={styles.name}>{name}</span>
        <Icon name="chevron-down" size={16} />
      </button>
      <div id={menuId} className={styles.menu} hidden={!open}>
        <div className={styles.identity}>
          <Avatar avatar={avatar} name={name} className={styles.avatarLarge} />
          <span className={styles.identityText}>
            <span className={styles.identityName}>{name}</span>
            <span className={styles.identityRole}>
              {name === signInName ? role : t('shell.identityRole', { name: signInName, role })}
            </span>
          </span>
        </div>
        <button
          type="button"
          className={styles.item}
          onClick={() => {
            leave(true);
          }}
        >
          <Icon name="users" size={18} />
          <span>{t('shell.switchUser')}</span>
        </button>
        <button
          type="button"
          className={styles.item}
          onClick={() => {
            leave(false);
          }}
        >
          <Icon name="sign-out" size={18} />
          <span>{t('shell.signOut')}</span>
        </button>
      </div>
    </div>
  );
}
