import { Suspense, useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';
import { useAtom, useAtomValue } from 'jotai';
import { signOut } from '@/app/services';
import { useLiveMonitoring } from '@/features/live/useLiveMonitoring';
import { liveStatusAtom } from '@/shared/state/live';
import { themeAtom } from '@/shared/state/theme';
import { Button, Skeleton } from '@/shared/ui';
import styles from './AppLayout.module.css';

const NAV = [
  { to: '/dashboard', label: 'Dashboard' },
  { to: '/sessions', label: 'Sessions' },
  { to: '/statistics', label: 'Statistics' },
  { to: '/files', label: 'Files' },
  { to: '/settings', label: 'Monitoring & export' },
] as const;

const LIVE_LABEL = {
  connecting: 'Connecting…',
  live: 'Live',
  reconnecting: 'Reconnecting…',
  off: 'Offline',
} as const;
const LIVE_CLASS = {
  connecting: styles.stateWaiting,
  live: styles.stateLive,
  reconnecting: styles.stateWaiting,
  off: styles.stateOff,
} as const;

/** Signed-in layout: navigation, live connection indicator, theme switch, sign-out; pages render in <Outlet />. */
export function AppLayout() {
  useLiveMonitoring();
  const live = useAtomValue(liveStatusAtom);
  const [theme, setTheme] = useAtom(themeAtom);
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();

  useEffect(() => setMenuOpen(false), [location.pathname]);

  return (
    <div className={styles.shell}>
      <a href="#main" className={styles.skip}>
        Skip to content
      </a>
      <header className={styles.topbar}>
        <button
          type="button"
          className={styles.menuButton}
          aria-expanded={menuOpen}
          aria-controls="main-nav"
          onClick={() => setMenuOpen((open) => !open)}
        >
          <span aria-hidden="true">☰</span>
          <span className="visually-hidden">Menu</span>
        </button>
        <span className={styles.brand}>File Streaming Monitor</span>
        <span className={`${styles.live} ${LIVE_CLASS[live]}`} role="status" data-testid="live-status">
          <span className={styles.dot} aria-hidden="true" />
          {LIVE_LABEL[live]}
        </span>
        <div className={styles.topActions}>
          <Button
            variant="ghost"
            size="s"
            onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
            aria-label={theme === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'}
          >
            {theme === 'dark' ? '☀' : '☾'}
          </Button>
          <Button variant="secondary" size="s" onClick={() => signOut(null)}>
            Sign out
          </Button>
        </div>
      </header>

      <nav id="main-nav" className={`${styles.nav} ${menuOpen ? styles.navOpen : ''}`} aria-label="Main">
        <ul>
          {NAV.map((item) => (
            <li key={item.to}>
              <NavLink
                to={item.to}
                className={({ isActive }) => (isActive ? `${styles.link} ${styles.active}` : styles.link)}
              >
                {item.label}
              </NavLink>
            </li>
          ))}
        </ul>
      </nav>

      <main id="main" className={styles.main} tabIndex={-1}>
        <Suspense fallback={<Skeleton lines={6} />}>
          <Outlet />
        </Suspense>
      </main>
    </div>
  );
}
