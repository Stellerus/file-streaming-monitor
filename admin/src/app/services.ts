import { createAdminApi } from '@/shared/api/adminApi';
import { HttpClient } from '@/shared/api/httpClient';
import { describeError } from '@/shared/api/ApiError';
import { logger } from '@/shared/lib/logger';
import { authAtom, signOutReasonAtom } from '@/shared/state/auth';
import { appStore } from '@/shared/state/store';
import { pushToastAtom } from '@/shared/state/toasts';

const baseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/$/, '');

export const http = new HttpClient({
  baseUrl,
  getToken: () => appStore.get(authAtom).token,
});

export const api = createAdminApi(http);

/**
 * Global error handler for API calls (the "interceptor"):
 * 401 → sign out and go to the sign-in page with a reason; 403 / 429 / 5xx / network → toast.
 * 404 and 400 are left to the page, which shows them in place (not found state, form field errors).
 */
/** Clears the token; the router then shows the sign-in page with this reason. */
export function signOut(reason: string | null): void {
  appStore.set(signOutReasonAtom, reason);
  appStore.set(authAtom, { token: null, remember: false });
}

http.onError((error, path) => {
  logger.error(`API ${error.status || error.kind} on ${path}`, error.problem ?? error.message);

  if (error.status === 401) {
    if (appStore.get(authAtom).token !== null) {
      signOut('Your session has expired or the token was changed. Sign in again.');
    }
    return;
  }
  if (error.status === 404 || error.status === 400) return;
  appStore.set(pushToastAtom, { kind: 'error', message: describeError(error) });
});
