import { useEffect } from 'react';
import { useAtomValue, useSetAtom } from 'jotai';
import { api, http, signOut } from '@/app/services';
import { ApiError } from '@/shared/api/ApiError';
import type { MonitoringSnapshot, MonitoringSettings } from '@/shared/api/types';
import { logger } from '@/shared/lib/logger';
import { authAtom } from '@/shared/state/auth';
import { liveStatusAtom, recordSnapshotAtom } from '@/shared/state/live';
import { reconnectDelay } from './reconnect';

/** How often the token is checked while the stream keeps failing (EventSource does not expose the HTTP status). */
const TOKEN_CHECK_MS = 10_000;

/**
 * Keeps one Server-Sent Events connection to /api/admin/monitoring/stream while the administrator is signed in
 * and writes every snapshot to the global live state.
 *
 * Reconnection has two cases. After a network drop EventSource reconnects by itself (the server asks for 2 s with
 * its `retry` field). But when a reconnection attempt gets an HTTP error — typically 502 from nginx while the
 * server container restarts — EventSource closes for good. The hook then opens a new connection itself, with a
 * growing pause (1 s, 2 s, 4 s … 15 s). Every snapshot is complete, so nothing has to be replayed after reconnecting.
 */
export function useLiveMonitoring(): void {
  const token = useAtomValue(authAtom).token;
  const record = useSetAtom(recordSnapshotAtom);
  const setStatus = useSetAtom(liveStatusAtom);

  useEffect(() => {
    if (!token || typeof EventSource === 'undefined') {
      setStatus('off');
      return;
    }

    let source: EventSource | null = null;
    let retryTimer: ReturnType<typeof setTimeout> | undefined;
    let attempt = 0;
    let lastTokenCheck = 0;
    let stopped = false;

    const checkToken = () => {
      const now = Date.now();
      if (now - lastTokenCheck < TOKEN_CHECK_MS) return;
      lastTokenCheck = now;
      http.request<MonitoringSettings>('/api/admin/monitoring', { silent: true }).catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 401) {
          stopped = true;
          clearTimeout(retryTimer);
          source?.close();
          signOut('Your session has expired or the token was changed. Sign in again.');
        }
      });
    };

    const connect = () => {
      const current = new EventSource(api.monitoringStreamUrl(token));
      source = current;

      current.addEventListener('snapshot', (event) => {
        attempt = 0;
        try {
          record(JSON.parse((event as MessageEvent<string>).data) as MonitoringSnapshot);
          setStatus('live');
        } catch (error) {
          logger.warn('Ignored a malformed monitoring snapshot', error);
        }
      });

      current.onerror = () => {
        if (stopped) return;
        setStatus('reconnecting');
        checkToken();
        if (current.readyState === EventSource.CLOSED) {
          // The browser gave up (HTTP error instead of an event stream): try again ourselves.
          const delay = reconnectDelay(attempt++);
          logger.info('Live stream closed; opening a new one', { delayMs: delay });
          retryTimer = setTimeout(() => {
            if (!stopped) connect();
          }, delay);
        }
      };
    };

    setStatus('connecting');
    connect();

    return () => {
      stopped = true;
      clearTimeout(retryTimer);
      source?.close();
      setStatus('off');
    };
  }, [token, record, setStatus]);
}
