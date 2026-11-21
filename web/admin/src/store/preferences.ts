import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { DEFAULT_ACCENT, isAccentId } from '../theme/accents';

type ThemePreference = 'system' | 'dark' | 'light';

interface PreferencesState {
  theme: ThemePreference;
  accent: string;
  locale: string | null;
  setTheme: (theme: ThemePreference) => void;
  setAccent: (accent: string) => void;
  setLocale: (locale: string) => void;
}

export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'system',
      accent: DEFAULT_ACCENT,
      locale: null,
      setTheme: (theme) => {
        set({ theme });
      },
      setAccent: (accent) => {
        if (isAccentId(accent)) {
          set({ accent });
        }
      },
      setLocale: (locale) => {
        set({ locale });
      },
    }),
    {
      name: 'opdsy-admin-preferences',
      storage: createJSONStorage(() => localStorage),
      partialize: (state) => ({ theme: state.theme, accent: state.accent, locale: state.locale }),
    },
  ),
);
