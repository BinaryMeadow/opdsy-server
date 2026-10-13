import { useEffect } from 'react';
import { changeLanguage, effectiveLanguage } from '../i18n';
import type { ThemePreference } from './preferences';
import { resolveTheme, usePreferences } from './preferences';

const LIGHT_QUERY = '(prefers-color-scheme: light)';

export function applyAppearance(theme: ThemePreference, accent: string): void {
  const root = document.documentElement;
  root.dataset.theme = resolveTheme(theme, window.matchMedia(LIGHT_QUERY).matches);
  root.dataset.accent = accent;
}

export function useAppearance(): void {
  const theme = usePreferences((state) => state.theme);
  const accent = usePreferences((state) => state.accent);
  const locale = usePreferences((state) => state.locale);
  useEffect(() => {
    applyAppearance(theme, accent);
    const media = window.matchMedia(LIGHT_QUERY);
    const listener = (): void => {
      applyAppearance(theme, accent);
    };
    media.addEventListener('change', listener);
    return () => {
      media.removeEventListener('change', listener);
    };
  }, [theme, accent]);
  useEffect(() => {
    void changeLanguage(effectiveLanguage(locale));
  }, [locale]);
}
