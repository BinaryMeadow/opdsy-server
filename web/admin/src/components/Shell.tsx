import type { ReactNode } from 'react';
import { useEffect, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, NavLink, Outlet, useLocation } from 'react-router';
import { isAdmin, useSession, useSignOut } from '../api/session';
import { cx } from './format';
import styles from './Shell.module.css';
import { UpdateNotice } from './UpdateNotice';

const NAV_ITEMS = [
  { to: '/', key: 'nav.dashboard', end: true },
  { to: '/libraries', key: 'nav.libraries', end: false },
  { to: '/organisation', key: 'nav.organisation', end: false },
  { to: '/publications', key: 'nav.publications', end: false },
  { to: '/scans', key: 'nav.scans', end: false },
  { to: '/users', key: 'nav.users', end: false },
  { to: '/health', key: 'nav.health', end: false },
  { to: '/logs', key: 'nav.logs', end: false },
  { to: '/data', key: 'nav.data', end: false },
  { to: '/settings', key: 'nav.settings', end: false },
] as const;

function navClass({ isActive }: { isActive: boolean }): string {
  return cx(styles.navLink, isActive && styles.navLinkActive);
}

function useMenu(pathname: string): [boolean, (open: boolean) => void] {
  const [menuOpen, setMenuOpen] = useState(false);
  const [previousPath, setPreviousPath] = useState(pathname);
  if (previousPath !== pathname) {
    setPreviousPath(pathname);
    setMenuOpen(false);
  }
  useEffect(() => {
    if (!menuOpen) {
      return undefined;
    }
    const onKey = (event: KeyboardEvent): void => {
      if (event.key === 'Escape') {
        setMenuOpen(false);
      }
    };
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('keydown', onKey);
    };
  }, [menuOpen]);
  return [menuOpen, setMenuOpen];
}

interface HeaderActionsProps {
  userName: string | null | undefined;
  menuOpen: boolean;
  navId: string;
  onToggleMenu: () => void;
}

function HeaderActions({ userName, menuOpen, navId, onToggleMenu }: HeaderActionsProps): ReactNode {
  const { t } = useTranslation();
  const signOut = useSignOut();
  return (
    <div className={styles.headerActions}>
      <span className={styles.userName}>{userName}</span>
      <button
        type="button"
        className={styles.headerButton}
        onClick={() => {
          signOut.mutate();
        }}
      >
        {t('shell.signOut')}
      </button>
      <button
        type="button"
        className={styles.menuButton}
        aria-expanded={menuOpen}
        aria-controls={navId}
        onClick={onToggleMenu}
      >
        {t('shell.menu')}
      </button>
    </div>
  );
}

function Navigation({ id, open }: { id: string; open: boolean }): ReactNode {
  const { t } = useTranslation();
  return (
    <nav
      id={id}
      className={cx(styles.nav, open && styles.navOpen)}
      aria-label={t('shell.navigation')}
    >
      <ul className={styles.navList}>
        {NAV_ITEMS.map((item) => (
          <li key={item.to}>
            <NavLink to={item.to} end={item.end} className={navClass}>
              {t(item.key)}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  );
}

export function Shell({ children }: { children?: ReactNode }): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useMenu(location.pathname);
  const navId = useId();
  const admin = isAdmin(session.data);
  return (
    <div className={styles.shell}>
      <a className={styles.skipLink} href="#main">
        {t('shell.skipToContent')}
      </a>
      <header className={styles.header}>
        <div className={styles.headerInner}>
          <Link
            to={admin ? '/' : '/sign-in'}
            className={styles.homeLink}
            aria-label={t('shell.home')}
            data-testid="opdsy-home"
          >
            <img className={styles.icon} src="/branding/icon" alt="" width={32} height={32} />
          </Link>
          <div className={styles.headerEnd}>
            <span className={admin ? styles.productNameCompact : styles.productName}>
              {t('app.name')}
            </span>
            {admin ? (
              <HeaderActions
                userName={session.data?.userName}
                menuOpen={menuOpen}
                navId={navId}
                onToggleMenu={() => {
                  setMenuOpen(!menuOpen);
                }}
              />
            ) : null}
          </div>
        </div>
      </header>
      <div className={styles.body}>
        {admin ? <Navigation id={navId} open={menuOpen} /> : null}
        <main id="main" className={styles.main} tabIndex={-1}>
          {admin ? <UpdateNotice /> : null}
          {children ?? <Outlet />}
        </main>
      </div>
    </div>
  );
}
