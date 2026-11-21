import type { ReactNode } from 'react';
import { useEffect, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router';
import { isAdmin, useSession, useSignOut } from '../api/session';
import { useHealth } from '../api/system';
import { cx } from './format';
import { Icon } from './Icon';
import type { Area, NavItem, NavLibrary } from './navigation';
import { navGroups } from './navigation';
import styles from './Shell.module.css';
import { UpdateNotice } from './UpdateNotice';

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

function HealthChip(): ReactNode {
  const { t } = useTranslation();
  const health = useHealth();
  if (health.data === undefined) {
    return null;
  }
  const healthy = health.data.status.toLowerCase() === 'healthy';
  return (
    <Link to="/health" className={cx(styles.healthChip, !healthy && styles.healthChipWarning)}>
      <span className={styles.healthDot} aria-hidden="true" />
      <span>{t(`health.statuses.${healthy ? 'healthy' : 'degraded'}`)}</span>
      <span className={styles.healthVersion}>{health.data.version}</span>
    </Link>
  );
}

interface AccountProps {
  userName: string | null | undefined;
  admin: boolean;
}

function Account({ userName, admin }: AccountProps): ReactNode {
  const { t } = useTranslation();
  const signOut = useSignOut();
  const name = userName ?? '';
  return (
    <div className={styles.account}>
      <span className={styles.avatar} aria-hidden="true">
        {name.slice(0, 1).toUpperCase()}
      </span>
      <span className={styles.accountText}>
        <span className={styles.userName}>{name}</span>
        <span className={styles.userRole}>
          {admin ? t('users.roles.admin') : t('users.roles.reader')}
        </span>
      </span>
      <button
        type="button"
        className={styles.signOut}
        onClick={() => {
          signOut.mutate();
        }}
      >
        <Icon name="sign-out" size={18} />
        <span>{t('shell.signOut')}</span>
      </button>
    </div>
  );
}

function matchesQuery(search: string, query: NavItem['query']): boolean {
  if (query === undefined) {
    return true;
  }
  const params = new URLSearchParams(search);
  return Object.entries(query).every(([name, value]) => params.get(name) === value);
}

function NavEntry({ item }: { item: NavItem }): ReactNode {
  const { t } = useTranslation();
  const location = useLocation();
  const content = (
    <>
      <span className={styles.navIcon}>
        <Icon name={item.icon} size={20} />
      </span>
      <span>{item.label ?? t(item.key)}</span>
    </>
  );
  if (item.external === true) {
    return (
      <a href={item.to} className={styles.navLink}>
        {content}
      </a>
    );
  }
  return (
    <NavLink
      to={item.to}
      end={item.end === true}
      className={({ isActive }) =>
        navClass({ isActive: isActive && matchesQuery(location.search, item.query) })
      }
    >
      {content}
    </NavLink>
  );
}

interface SidebarProps extends AccountProps {
  id: string;
  open: boolean;
  area: Area;
  webLibrary: boolean;
  libraries: readonly NavLibrary[];
}

function Sidebar({
  id,
  open,
  userName,
  admin,
  area,
  webLibrary,
  libraries,
}: SidebarProps): ReactNode {
  const { t } = useTranslation();
  const groupId = useId();
  return (
    <div id={id} className={cx(styles.sidebar, open && styles.sidebarOpen)}>
      <nav className={styles.nav} aria-label={t('shell.navigation')}>
        {navGroups({ area, admin, webLibrary, libraries }).map((group) => (
          <div key={group.key} className={styles.navGroup}>
            <span id={`${groupId}-${group.key}`} className={styles.navGroupLabel}>
              {t(group.key)}
            </span>
            <ul className={styles.navList} aria-labelledby={`${groupId}-${group.key}`}>
              {group.items.map((item) => (
                <li key={item.key}>
                  <NavEntry item={item} />
                </li>
              ))}
            </ul>
          </div>
        ))}
      </nav>
      <Account userName={userName} admin={admin} />
    </div>
  );
}

function HeaderSearch(): ReactNode {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [query, setQuery] = useState('');
  return (
    <form
      role="search"
      className={styles.search}
      onSubmit={(event) => {
        event.preventDefault();
        const value = query.trim();
        void navigate(value === '' ? '/browse' : `/browse?q=${encodeURIComponent(value)}`);
      }}
    >
      <Icon name="search" size={18} className={styles.searchIcon} />
      <input
        type="search"
        className={styles.searchInput}
        aria-label={t('library.search.label')}
        placeholder={t('library.search.placeholder')}
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
        }}
      />
    </form>
  );
}

interface ShellHeaderProps {
  navigable: boolean;
  library: boolean;
  admin: boolean;
  menuOpen: boolean;
  navId: string;
  onMenu: () => void;
}

function ShellHeader({
  navigable,
  library,
  admin,
  menuOpen,
  navId,
  onMenu,
}: ShellHeaderProps): ReactNode {
  const { t } = useTranslation();
  return (
    <header className={styles.header}>
      <div className={styles.headerInner}>
        <Link
          to={navigable ? '/' : '/sign-in'}
          className={styles.homeLink}
          aria-label={t('shell.home')}
          data-testid="opdsy-home"
        >
          <img className={styles.icon} src="/branding/icon" alt="" width={36} height={36} />
        </Link>
        <span className={styles.brand}>
          <span className={styles.productName}>{t('app.name')}</span>
          {admin && !library ? <span className={styles.brandBadge}>{t('shell.badge')}</span> : null}
        </span>
        {navigable ? (
          <div className={styles.headerActions}>
            {library ? <HeaderSearch /> : <HealthChip />}
            <button
              type="button"
              className={styles.menuButton}
              aria-expanded={menuOpen}
              aria-controls={navId}
              onClick={onMenu}
            >
              <Icon name={menuOpen ? 'close' : 'menu'} size={20} />
              <span className={styles.menuLabel}>{t('shell.menu')}</span>
            </button>
          </div>
        ) : null}
      </div>
    </header>
  );
}

interface ShellProps {
  area?: Area;
  libraries?: readonly NavLibrary[];
  children?: ReactNode;
}

const NO_LIBRARIES: readonly NavLibrary[] = [];

export function Shell({
  area = 'admin',
  libraries = NO_LIBRARIES,
  children,
}: ShellProps): ReactNode {
  const { t } = useTranslation();
  const session = useSession();
  const location = useLocation();
  const [menuOpen, setMenuOpen] = useMenu(location.pathname);
  const navId = useId();
  const admin = isAdmin(session.data);
  const library = area === 'library';
  const navigable = library ? session.data?.authenticated === true : admin;
  return (
    <div className={styles.shell}>
      <a className={styles.skipLink} href="#main">
        {t('shell.skipToContent')}
      </a>
      <ShellHeader
        navigable={navigable}
        library={library}
        admin={admin}
        menuOpen={menuOpen}
        navId={navId}
        onMenu={() => {
          setMenuOpen(!menuOpen);
        }}
      />
      <div className={styles.body}>
        {navigable ? (
          <Sidebar
            id={navId}
            open={menuOpen}
            userName={session.data?.userName}
            admin={admin}
            area={area}
            webLibrary={session.data?.webLibrary === true}
            libraries={libraries}
          />
        ) : null}
        <main id="main" className={styles.main} tabIndex={-1}>
          {admin && !library ? <UpdateNotice /> : null}
          {children ?? <Outlet />}
        </main>
      </div>
    </div>
  );
}
