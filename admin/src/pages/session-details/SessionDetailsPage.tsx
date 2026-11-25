import { Link, useParams } from 'react-router-dom';
import { api } from '@/app/services';
import { ApiError } from '@/shared/api/ApiError';
import { useAsync } from '@/shared/hooks/useAsync';
import { useInterval } from '@/shared/hooks/useInterval';
import {
  formatBytes,
  formatDateTime,
  formatDuration,
  formatPercent,
  formatSpeed,
  progressFraction,
} from '@/shared/lib/format';
import { Card, EmptyState, ErrorState, PageHeader, ProgressBar, Skeleton, StatusBadge } from '@/shared/ui';
import styles from './SessionDetailsPage.module.css';

/** W3 Session details (US-4.2). An active session refreshes every 2 s; an unknown id shows a not-found state. */
export function SessionDetailsPage() {
  const { id = '' } = useParams();
  const session = useAsync((signal) => api.getSession(id, signal), [id]);
  useInterval(session.reload, session.data?.status === 'active' ? 2000 : null);

  const notFound = session.error instanceof ApiError && session.error.status === 404;
  const s = session.data;

  return (
    <>
      <p className={styles.back}>
        <Link to="/sessions">← All sessions</Link>
      </p>
      <PageHeader title="Session" description={s ? s.fileName : undefined} />

      {notFound ? (
        <EmptyState title="Session not found.">
          It may have been recorded before the server restarted.
        </EmptyState>
      ) : session.error && !s ? (
        <ErrorState error={session.error} onRetry={session.reload} />
      ) : !s ? (
        <Skeleton lines={8} label="Loading the session…" />
      ) : (
        <Card title={<StatusBadge status={s.status} />}>
          <div className={styles.progress}>
            <ProgressBar value={progressFraction(s.bytesSent, s.bytesExpected)} label="Bytes sent" />
            <span>
              {formatBytes(s.bytesSent)} of {formatBytes(s.bytesExpected)} (
              {formatPercent(progressFraction(s.bytesSent, s.bytesExpected))})
            </span>
          </div>
          <dl className={styles.grid}>
            <dt>File</dt>
            <dd>{s.fileName}</dd>
            <dt>HTTP status</dt>
            <dd>{s.statusCode ?? '— (in progress)'}</dd>
            <dt>Error code</dt>
            <dd>{s.errorCode ? <code>{s.errorCode}</code> : '—'}</dd>
            <dt>Byte range</dt>
            <dd>{s.rangeStart === null ? 'Whole file' : `${s.rangeStart} – ${s.rangeEnd ?? 'end'}`}</dd>
            <dt>Started</dt>
            <dd>{formatDateTime(s.startedAt)}</dd>
            <dt>Ended</dt>
            <dd>{formatDateTime(s.endedAt)}</dd>
            <dt>Duration</dt>
            <dd>{formatDuration(s.durationMs)}</dd>
            <dt>Average speed</dt>
            <dd>{formatSpeed(s.averageBytesPerSecond)}</dd>
            <dt>Current speed</dt>
            <dd>{s.status === 'active' ? formatSpeed(s.currentBytesPerSecond) : '—'}</dd>
            <dt>Client id</dt>
            <dd>{s.clientId ?? '—'}</dd>
            <dt>Transfer id</dt>
            <dd>
              {s.transferId ? (
                <Link to={`/sessions?q=${encodeURIComponent(s.transferId)}`}>{s.transferId}</Link>
              ) : (
                '—'
              )}
            </dd>
            <dt>Session id</dt>
            <dd>
              <code>{s.id}</code>
            </dd>
          </dl>
        </Card>
      )}
    </>
  );
}
