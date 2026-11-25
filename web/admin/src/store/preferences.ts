import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { DEFAULT_ACCENT, isAccentId } from '../theme/accents';

type ThemePreference = 'system' | 'dark' | 'light';

export const PAGE_SIZES = [24, 48, 96, 144, 192] as const;
const DEFAULT_PAGE_SIZE = 48;

function isPageSize(value: unknown): value is number {
  return typeof value === 'number' && (PAGE_SIZES as readonly number[]).includes(value);
}

interface PreferencesState {
  theme: ThemePreference;
  accent: string;
  locale: string | null;
  parallax: boolean;
  pageSize: number;
  setTheme: (theme: ThemePreference) => void;
  setAccent: (accent: string) => void;
  setLocale: (locale: string) => void;
  setParallax: (parallax: boolean) => void;
  setPageSize: (pageSize: number) => void;
}

export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'system',
      accent: DEFAULT_ACCENT,
      locale: null,
      parallax: true,
      pageSize: DEFAULT_PAGE_SIZE,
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
      setParallax: (parallax) => {
        set({ parallax });
      },
      setPageSize: (pageSize) => {
        if (isPageSize(pageSize)) {
          set({ pageSize });
        }
      },
    }),
    {
      name: 'opdsy-admin-preferences',
      storage: createJSONStorage(() => localStorage),
      partialize: (state) => ({
        theme: state.theme,
        accent: state.accent,
        locale: state.locale,
        parallax: state.parallax,
        pageSize: state.pageSize,
      }),
    },
  ),
);

export function usePageSize(): number {
  const pageSize = usePreferences((state) => state.pageSize);
  return isPageSize(pageSize) ? pageSize : DEFAULT_PAGE_SIZE;
}
