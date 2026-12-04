// Data models of the File Streaming Monitor API (docs/api/reference/openapi.yaml, components/schemas).

export type SessionStatus = 'active' | 'completed' | 'interrupted' | 'failed';

export const SESSION_STATUSES: readonly SessionStatus[] = ['active', 'completed', 'interrupted', 'failed'];

export type ErrorCode =
  | 'invalid_file_name'
  | 'file_not_found'
  | 'range_not_satisfiable'
  | 'server_error'
  | 'unauthorized'
  | 'session_not_found'
  | 'validation_failed'
  | 'rate_limited';

export interface FileItem {
  name: string;
  sizeBytes: number;
  contentType: string;
  modifiedAt: string;
}

export interface Session {
  id: string;
  fileName: string;
  clientId: string | null;
  transferId: string | null;
  status: SessionStatus;
  statusCode: number | null;
  errorCode: string | null;
  rangeStart: number | null;
  rangeEnd: number | null;
  bytesExpected: number;
  bytesSent: number;
  startedAt: string;
  endedAt: string | null;
  durationMs: number;
  averageBytesPerSecond: number;
  currentBytesPerSecond: number;
}

export interface Stats {
  generatedAt: string;
  from: string | null;
  to: string | null;
  activeSessions: number;
  totalBytesPerSecond: number;
  sessionsTotal: number;
  completed: number;
  interrupted: number;
  failed: number;
  errorRate: number;
  bytesSentTotal: number;
  errorsByType: Record<string, number>;
}

/** Aggregates of one sliding window of the live stream (the last 5 s or the last 60 s). */
export interface MonitoringWindow {
  seconds: number;
  coveredSeconds: number;
  bytesSent: number;
  averageBytesPerSecond: number;
  peakBytesPerSecond: number;
  p95SessionBytesPerSecond: number;
  peakActiveSessions: number;
  sessionsStarted: number;
  completed: number;
  interrupted: number;
  failed: number;
  errorRate: number;
}

export interface MonitoringSnapshot {
  /** When the snapshot was built: the transfers are as of this moment. */
  generatedAt: string;
  /** End of the one-second sample the speeds and windows come from (older for an extra snapshot after a change). */
  sampledAt: string;
  activeSessions: number;
  totalBytesPerSecond: number;
  transfers: Session[];
  /** Since API 1.2.0; empty when the server is older. */
  windows: MonitoringWindow[];
}

export interface MonitoringSettings {
  enabled: boolean;
}

/** Error body of every failed request (RFC 9457 Problem Details with a stable `code`). */
export interface Problem {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
  traceId?: string;
}

export interface Page<T> {
  items: T[];
  total: number;
}
