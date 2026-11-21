import { useEffect } from 'react';
import { changeLanguage, effectiveLanguage } from '../i18n';
import { usePreferences } from './preferences';

export function applyAppearance(accent: string): void {
  const root = document.documentElement;
  root.dataset.theme = 'dark';
  root.dataset.accent = accent;
}

export function useAppearance(): void {
  const accent = usePreferences((state) => state.accent);
  const locale = usePreferences((state) => state.locale);
  useEffect(() => {
    applyAppearance(accent);
  }, [accent]);
  useEffect(() => {
    void changeLanguage(effectiveLanguage(locale));
  }, [locale]);
}
