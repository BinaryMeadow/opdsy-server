import type { ReactNode, RefObject } from 'react';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { useSignOut } from '../api/session';
import { Icon } from './Icon';
import styles from './UserMenu.module.css';

interface UserMenuProps {
  userName: string | null | undefined;
  displayName: string | null | undefined;
  admin: boolean;
}

function useDismiss(
  open: boolean,
  close: () => void,
  container: RefObject<HTMLDivElement | null>,
  trigger: RefObject<HTMLButtonElement | null>,
): void {
  useEffect(() => {
    if (!open) {
      return undefined;
    }
    const onPointer = (event: PointerEvent): void => {
      if (!(event.target instanceof Node) || container.current?.contains(event.target) !== true) {
        close();
      }
    };
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        close();
        trigger.current?.focus();
      }
    };
    document.addEventListener('pointerdown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('pointerdown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open, close, container, trigger]);
}

export function UserMenu({ userName, displayName, admin }: UserMenuProps): ReactNode {
  const { t } = useTranslation();
  const signOut = useSignOut();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const container = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const menuId = useId();
  const name = displayName ?? userName ?? '';
  const signInName = userName ?? '';
  const role = admin ? t('users.roles.admin') : t('users.roles.reader');
  useDismiss(
    open,
    () => {
      setOpen(false);
    },
    container,
    trigger,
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
        <span className={styles.avatar} aria-hidden="true">
          {name.slice(0, 1).toUpperCase()}
        </span>
        <span className={styles.name}>{name}</span>
        <Icon name="chevron-down" size={16} />
      </button>
      <div id={menuId} className={styles.menu} hidden={!open}>
        <div className={styles.identity}>
          <span className={styles.avatarLarge} aria-hidden="true">
            {name.slice(0, 1).toUpperCase()}
          </span>
          <span className={styles.identityText}>
            <span className={styles.identityName}>{name}</span>
            <span className={styles.identityRole}>
              {name === signInName ? role : `${signInName} · ${role}`}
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
