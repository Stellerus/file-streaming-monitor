import { useEffect } from 'react';
import { useAtomValue, useSetAtom } from 'jotai';
import { api, http, signOut } from '@/app/services';
import { ApiError } from '@/shared/api/ApiError';
import type { MonitoringSnapshot, MonitoringSettings } from '@/shared/api/types';
import { logger } from '@/shared/lib/logger';
import { authAtom } from '@/shared/state/auth';
import { liveStatusAtom, recordSnapshotAtom } from '@/shared/state/live';

/**
 * Keeps one Server-Sent Events connection to /api/admin/monitoring/stream while the administrator is signed in
 * and writes every snapshot to the global live state. EventSource reconnects by itself; on an error the hook
 * checks once in a while whether the token is still valid, because EventSource does not expose the HTTP status.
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

    setStatus('connecting');
    const source = new EventSource(api.monitoringStreamUrl(token));
    let lastCheck = 0;

    source.addEventListener('snapshot', (event) => {
      try {
        record(JSON.parse((event as MessageEvent<string>).data) as MonitoringSnapshot);
        setStatus('live');
      } catch (error) {
        logger.warn('Ignored a malformed monitoring snapshot', error);
      }
    });

    source.onerror = () => {
      setStatus('reconnecting');
      const now = Date.now();
      if (now - lastCheck < 10_000) return;
      lastCheck = now;
      http.request<MonitoringSettings>('/api/admin/monitoring', { silent: true }).catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 401) {
          source.close();
          signOut('Your session has expired or the token was changed. Sign in again.');
        }
      });
    };

    return () => {
      source.close();
      setStatus('off');
    };
  }, [token, record, setStatus]);
}
