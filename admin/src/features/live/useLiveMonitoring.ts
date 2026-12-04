import { useEffect } from 'react';
import { useAtomValue, useSetAtom } from 'jotai';
import { api, http, signOut } from '@/app/services';
import { ApiError } from '@/shared/api/ApiError';
import type { MonitoringSnapshot, MonitoringSettings } from '@/shared/api/types';
import { logger } from '@/shared/lib/logger';
import { authAtom } from '@/shared/state/auth';
import { liveStatusAtom, recordSnapshotAtom } from '@/shared/state/live';
import { reconnectDelay, STALL_MS } from './reconnect';

/** How often the token is checked while the stream keeps failing (EventSource does not expose the HTTP status). */
const TOKEN_CHECK_MS = 10_000;

/**
 * Keeps one Server-Sent Events connection to /api/admin/monitoring/stream while the administrator is signed in
 * and writes every snapshot to the global live state.
 *
 * Three ways a connection can fail, and what happens:
 * - Network drop: EventSource reconnects by itself (the server asks for 2 s with its `retry` field).
 * - HTTP error on a reconnection attempt, typically 502 from nginx while the server restarts: EventSource closes
 *   for good, so the hook opens a new connection itself with a growing pause (1 s, 2 s, 4 s … 15 s).
 * - Silent connection (no close, no data, e.g. a half-open TCP connection): the server sends a snapshot every
 *   second, so after STALL_MS without one the hook treats the stream as lost and reconnects the same way.
 * Every snapshot is complete, so nothing has to be replayed after reconnecting.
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
    let lastEventAt = Date.now();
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

    const scheduleReconnect = () => {
      source?.close();
      source = null;
      const delay = reconnectDelay(attempt++);
      logger.info('Live stream lost; opening a new one', { delayMs: delay });
      retryTimer = setTimeout(() => {
        if (!stopped) connect();
      }, delay);
    };

    const connect = () => {
      const current = new EventSource(api.monitoringStreamUrl(token));
      source = current;
      lastEventAt = Date.now();

      current.addEventListener('snapshot', (event) => {
        attempt = 0;
        lastEventAt = Date.now();
        try {
          record(JSON.parse((event as MessageEvent<string>).data) as MonitoringSnapshot);
          setStatus('live');
        } catch (error) {
          logger.warn('Ignored a malformed monitoring snapshot', error);
        }
      });

      current.onerror = () => {
        if (stopped || source !== current) return;
        setStatus('reconnecting');
        checkToken();
        // The browser gave up (HTTP error instead of an event stream): try again ourselves.
        if (current.readyState === EventSource.CLOSED) scheduleReconnect();
      };
    };

    // Watchdog for connections that neither deliver nor fail.
    const watchdog = setInterval(() => {
      if (stopped || !source || Date.now() - lastEventAt <= STALL_MS) return;
      setStatus('reconnecting');
      scheduleReconnect();
    }, 1000);

    setStatus('connecting');
    connect();

    return () => {
      stopped = true;
      clearTimeout(retryTimer);
      clearInterval(watchdog);
      source?.close();
      setStatus('off');
    };
  }, [token, record, setStatus]);
}
