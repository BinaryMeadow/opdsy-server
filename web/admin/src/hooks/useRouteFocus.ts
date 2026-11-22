import { useEffect } from 'react';
import { useLocation } from 'react-router';

const SETTLE_MS = 5000;

let previous: string | null = null;

function focusHeading(): boolean {
  const heading = document.querySelector<HTMLElement>('main h1') ?? document.querySelector('h1');
  if (heading === null) {
    return false;
  }
  if (!heading.hasAttribute('tabindex')) {
    heading.tabIndex = -1;
  }
  heading.focus();
  return true;
}

export function useRouteFocus(): void {
  const { pathname } = useLocation();
  useEffect(() => {
    const initial = previous === null;
    if (previous === pathname) {
      return undefined;
    }
    previous = pathname;
    if (initial) {
      return undefined;
    }
    if (focusHeading()) {
      return undefined;
    }
    document.getElementById('main')?.focus();
    const observer = new MutationObserver(() => {
      if (focusHeading()) {
        observer.disconnect();
      }
    });
    observer.observe(document.body, { childList: true, subtree: true });
    const timer = window.setTimeout(() => {
      observer.disconnect();
    }, SETTLE_MS);
    return () => {
      observer.disconnect();
      window.clearTimeout(timer);
    };
  }, [pathname]);
}
