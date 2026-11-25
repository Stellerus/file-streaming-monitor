import { atom } from 'jotai';

export type Theme = 'light' | 'dark';

const KEY = 'fsm.theme';

function initialTheme(): Theme {
  try {
    const saved = localStorage.getItem(KEY);
    if (saved === 'light' || saved === 'dark') return saved;
  } catch {
    // storage blocked: fall back to the system preference
  }
  return typeof window !== 'undefined' && window.matchMedia?.('(prefers-color-scheme: dark)').matches
    ? 'dark'
    : 'light';
}

const baseThemeAtom = atom<Theme>(initialTheme());

export const themeAtom = atom(
  (get) => get(baseThemeAtom),
  (_get, set, theme: Theme) => {
    try {
      localStorage.setItem(KEY, theme);
    } catch {
      // not critical
    }
    document.documentElement.dataset.theme = theme;
    set(baseThemeAtom, theme);
  },
);
