import { atom } from 'jotai';
import { logger } from '@/shared/lib/logger';

const KEY = 'fsm.adminToken';

export interface AuthState {
  token: string | null;
  /** true: kept in localStorage (this device); false: sessionStorage (until the tab is closed). */
  remember: boolean;
}

/**
 * The token is never part of the code or the build: the administrator types it in, and it is kept only in the
 * browser storage the administrator chose. sessionStorage is the default; it is cleared when the tab closes.
 */
function readStoredAuth(): AuthState {
  try {
    const session = sessionStorage.getItem(KEY);
    if (session) return { token: session, remember: false };
    const local = localStorage.getItem(KEY);
    if (local) return { token: local, remember: true };
  } catch (error) {
    logger.warn('Browser storage is not available', error);
  }
  return { token: null, remember: false };
}

function writeStoredAuth(state: AuthState): void {
  try {
    sessionStorage.removeItem(KEY);
    localStorage.removeItem(KEY);
    if (state.token) (state.remember ? localStorage : sessionStorage).setItem(KEY, state.token);
  } catch (error) {
    logger.warn('Browser storage is not available', error);
  }
}

const baseAuthAtom = atom<AuthState>(readStoredAuth());

export const authAtom = atom(
  (get) => get(baseAuthAtom),
  (_get, set, next: AuthState) => {
    writeStoredAuth(next);
    set(baseAuthAtom, next);
  },
);

export const isSignedInAtom = atom((get) => get(authAtom).token !== null);

/** Why the user was sent to the sign-in page (shown there once). */
export const signOutReasonAtom = atom<string | null>(null);
