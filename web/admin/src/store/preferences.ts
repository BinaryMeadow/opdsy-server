import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { DEFAULT_ACCENT, isAccentId } from '../theme/accents';

type ThemePreference = 'system' | 'dark' | 'light';

export const PAGE_SIZES = [24, 48, 96, 144, 192] as const;
const DEFAULT_PAGE_SIZE = 48;

export const BACKDROP_AREAS = ['home', 'browse', 'book'] as const;
export type BackdropArea = (typeof BACKDROP_AREAS)[number];
type Backdrops = Record<BackdropArea, boolean>;
const ALL_BACKDROPS: Backdrops = { home: true, browse: true, book: true };

function isPageSize(value: unknown): value is number {
  return typeof value === 'number' && (PAGE_SIZES as readonly number[]).includes(value);
}

interface PreferencesState {
  theme: ThemePreference;
  accent: string;
  locale: string | null;
  backdrops: Backdrops;
  pageSize: number;
  recommendations: boolean;
  setTheme: (theme: ThemePreference) => void;
  setAccent: (accent: string) => void;
  setLocale: (locale: string) => void;
  setBackdrop: (area: BackdropArea, enabled: boolean) => void;
  setPageSize: (pageSize: number) => void;
  setRecommendations: (enabled: boolean) => void;
}

export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'system',
      accent: DEFAULT_ACCENT,
      locale: null,
      backdrops: ALL_BACKDROPS,
      pageSize: DEFAULT_PAGE_SIZE,
      recommendations: true,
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
      setBackdrop: (area, enabled) => {
        set((state) => ({ backdrops: { ...state.backdrops, [area]: enabled } }));
      },
      setPageSize: (pageSize) => {
        if (isPageSize(pageSize)) {
          set({ pageSize });
        }
      },
      setRecommendations: (recommendations) => {
        set({ recommendations });
      },
    }),
    {
      name: 'opdsy-admin-preferences',
      storage: createJSONStorage(() => localStorage),
      version: 1,
      migrate: (persisted, version) => {
        const { parallax, ...state } = (persisted ?? {}) as Partial<PreferencesState> & {
          parallax?: boolean;
        };
        return version < 1 && parallax === false
          ? { ...state, backdrops: { home: false, browse: false, book: false } }
          : state;
      },
      merge: (persisted, current) => {
        const saved = (persisted ?? {}) as Partial<PreferencesState>;
        return {
          ...current,
          ...saved,
          backdrops: { ...current.backdrops, ...saved.backdrops },
        };
      },
      partialize: (state) => ({
        theme: state.theme,
        accent: state.accent,
        locale: state.locale,
        backdrops: state.backdrops,
        pageSize: state.pageSize,
        recommendations: state.recommendations,
      }),
    },
  ),
);

export function usePageSize(): number {
  const pageSize = usePreferences((state) => state.pageSize);
  return isPageSize(pageSize) ? pageSize : DEFAULT_PAGE_SIZE;
}

export function useBackdrop(area: BackdropArea): boolean {
  return usePreferences((state) => state.backdrops[area]);
}
