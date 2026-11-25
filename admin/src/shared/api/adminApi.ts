import type { HttpClient } from './httpClient';
import type { FileItem, MonitoringSettings, Page, Session, SessionStatus, Stats } from './types';

export interface SessionQuery {
  status?: SessionStatus;
  limit?: number;
  offset?: number;
}

/** One typed function per endpoint of docs/api/reference/openapi.yaml used by the SPA. */
export function createAdminApi(http: HttpClient) {
  return {
    /** GET /api/admin/monitoring with a candidate token: used by the sign-in form to verify it. */
    async verifyToken(token: string): Promise<void> {
      await http.request<MonitoringSettings>('/api/admin/monitoring', { token, silent: true });
    },

    async listSessions(query: SessionQuery = {}, signal?: AbortSignal): Promise<Page<Session>> {
      const response = await http.request<Session[]>('/api/admin/sessions', {
        query: { status: query.status, limit: query.limit, offset: query.offset },
        signal,
      });
      const total = Number(response.headers.get('X-Total-Count') ?? response.data.length);
      return { items: response.data, total: Number.isFinite(total) ? total : response.data.length };
    },

    async getSession(id: string, signal?: AbortSignal): Promise<Session> {
      return (await http.request<Session>(`/api/admin/sessions/${encodeURIComponent(id)}`, { signal })).data;
    },

    async getStats(
      period: { from?: string; to?: string } = {},
      signal?: AbortSignal,
      silent = false,
    ): Promise<Stats> {
      return (await http.request<Stats>('/api/admin/stats', { query: period, signal, silent })).data;
    },

    async getMonitoring(signal?: AbortSignal): Promise<MonitoringSettings> {
      return (await http.request<MonitoringSettings>('/api/admin/monitoring', { signal })).data;
    },

    async setMonitoring(enabled: boolean): Promise<MonitoringSettings> {
      return (
        await http.request<MonitoringSettings>('/api/admin/monitoring', { method: 'PUT', body: { enabled } })
      ).data;
    },

    async exportSessions(format: 'csv' | 'json'): Promise<{ blob: Blob; fileName: string }> {
      const response = await http.request<Blob>('/api/admin/export/sessions', {
        query: { format },
        responseType: 'blob',
        timeoutMs: 60_000,
      });
      const disposition = response.headers.get('Content-Disposition') ?? '';
      const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
      return { blob: response.data, fileName: match?.[1] ?? `sessions.${format}` };
    },

    async listFiles(signal?: AbortSignal): Promise<FileItem[]> {
      return (await http.request<FileItem[]>('/api/files', { signal })).data;
    },

    fileContentUrl(name: string): string {
      return http.url(`/api/files/${encodeURIComponent(name)}/content`, { download: true });
    },

    /** EventSource cannot send headers, so the token goes in access_token (documented in the API guide). */
    monitoringStreamUrl(token: string): string {
      return http.url('/api/admin/monitoring/stream', { access_token: token });
    },
  };
}

export type AdminApi = ReturnType<typeof createAdminApi>;
