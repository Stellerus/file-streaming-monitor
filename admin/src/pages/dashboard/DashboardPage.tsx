import { useAtomValue } from 'jotai';
import { Link } from 'react-router-dom';
import { api } from '@/app/services';
import { useAsync } from '@/shared/hooks/useAsync';
import { useInterval } from '@/shared/hooks/useInterval';
import {
  formatBytes,
  formatDateTime,
  formatPercent,
  formatSpeed,
  progressFraction,
} from '@/shared/lib/format';
import { liveSnapshotAtom, liveStatusAtom, throughputHistoryAtom } from '@/shared/state/live';
import type { MonitoringWindow, Session } from '@/shared/api/types';
import {
  Card,
  DataTable,
  EmptyState,
  ErrorState,
  PageHeader,
  ProgressBar,
  SkeletonTiles,
  Sparkline,
  StatTile,
  type Column,
} from '@/shared/ui';
import styles from './DashboardPage.module.css';

type LiveColumn = 'file' | 'client' | 'progress' | 'speed';

const LIVE_COLUMNS: readonly Column<Session, LiveColumn>[] = [
  { key: 'file', header: 'File', render: (s) => <Link to={`/sessions/${s.id}`}>{s.fileName}</Link> },
  { key: 'client', header: 'Client', render: (s) => s.clientId ?? '—', hideOnMobile: true },
  {
    key: 'progress',
    header: 'Progress',
    render: (s) => {
      const fraction = progressFraction(s.bytesSent, s.bytesExpected);
      return (
        <div className={styles.progress}>
          <ProgressBar value={fraction} label={`${s.fileName}: ${formatPercent(fraction)}`} />
          <span>
            {formatBytes(s.bytesSent)} / {formatBytes(s.bytesExpected)}
          </span>
        </div>
      );
    },
  },
  { key: 'speed', header: 'Speed', render: (s) => formatSpeed(s.currentBytesPerSecond), align: 'right' },
];

/** One line of the sliding-windows table: a metric with its value in the last 5 s and in the last minute. */
interface WindowMetric {
  name: string;
  value: (w: MonitoringWindow) => string;
}

const WINDOW_METRICS: readonly WindowMetric[] = [
  { name: 'Average speed', value: (w) => formatSpeed(w.averageBytesPerSecond) },
  { name: 'Peak speed', value: (w) => formatSpeed(w.peakBytesPerSecond) },
  { name: 'Speed per session, p95', value: (w) => formatSpeed(w.p95SessionBytesPerSecond) },
  { name: 'Peak concurrent transfers', value: (w) => String(w.peakActiveSessions) },
  { name: 'Sessions started', value: (w) => String(w.sessionsStarted) },
  { name: 'Completed', value: (w) => String(w.completed) },
  { name: 'Interrupted', value: (w) => String(w.interrupted) },
  { name: 'Failed', value: (w) => String(w.failed) },
  { name: 'Error rate', value: (w) => formatPercent(w.errorRate) },
];

function windowName(seconds: number): string {
  return seconds >= 60 ? (seconds === 60 ? 'Last minute' : `Last ${seconds / 60} min`) : `Last ${seconds} s`;
}

/** Columns: the metric, then one column per window (the server sends the shortest window first). */
function windowColumns(windows: readonly MonitoringWindow[]): Column<WindowMetric, string>[] {
  return [
    { key: 'metric', header: 'Metric', render: (m) => m.name },
    ...windows.map((w) => ({
      key: String(w.seconds),
      header: windowName(w.seconds),
      render: (m: WindowMetric) => m.value(w),
      align: 'right' as const,
    })),
  ];
}

function ended(w: MonitoringWindow): number {
  return w.completed + w.interrupted + w.failed;
}

/**
 * W1 Dashboard (US-4.1). Everything that changes second by second comes from the event stream: active transfers,
 * total speed and the sliding windows (last 5 s, last minute), which the server aggregates as events arrive.
 * Totals since the start of the journal come from /api/admin/stats (database history), refreshed every 10 s.
 * While the stream is not live, no live value is shown as if it were current: a banner says since when the
 * connection is lost, the tiles fall back to the statistics and the live cards wait for the stream.
 */
export function DashboardPage() {
  const snapshot = useAtomValue(liveSnapshotAtom);
  const liveStatus = useAtomValue(liveStatusAtom);
  const history = useAtomValue(throughputHistoryAtom);
  const stats = useAsync((signal) => api.getStats({}, signal), []);

  useInterval(stats.reload, 10_000);

  const live = liveStatus === 'live';
  const current = live ? snapshot : null;
  const windows = current?.windows ?? [];
  const minute = windows.find((w) => w.seconds === 60);
  const waitingText =
    liveStatus === 'reconnecting' ? 'Waiting for the live stream…' : 'Connecting to the live stream…';

  return (
    <>
      <PageHeader
        title="Dashboard"
        description="Live server load (updated every second), sliding windows of the last 5 s and the last minute, and totals of the session journal."
      />

      {liveStatus === 'reconnecting' && snapshot && (
        <div className={styles.lost} role="status">
          <strong>Connection to the live stream lost.</strong> Last live data:{' '}
          {formatDateTime(snapshot.generatedAt)}. Reconnecting automatically; until then the tiles show
          statistics from the database.
        </div>
      )}

      {stats.error && !stats.data ? (
        <ErrorState error={stats.error} onRetry={stats.reload} />
      ) : !stats.data ? (
        <SkeletonTiles />
      ) : (
        <div className={styles.tiles}>
          <StatTile
            label="Active transfers"
            value={current?.activeSessions ?? stats.data.activeSessions}
            hint={
              live && minute
                ? `live · peak ${minute.peakActiveSessions} in the last minute`
                : 'from statistics'
            }
          />
          <StatTile
            label="Total speed"
            value={formatSpeed(current?.totalBytesPerSecond ?? stats.data.totalBytesPerSecond)}
            hint={
              minute ? `average ${formatSpeed(minute.averageBytesPerSecond)} over the last minute` : undefined
            }
          />
          {minute ? (
            <StatTile
              label="Error rate, last minute"
              value={formatPercent(minute.errorRate)}
              hint={`${minute.failed} failed of ${ended(minute)} ended`}
              tone={minute.errorRate > 0.05 ? 'bad' : 'good'}
            />
          ) : (
            <StatTile label="Error rate, last minute" value="—" hint={waitingText} />
          )}
          <StatTile
            label="Sessions in the journal"
            value={stats.data.sessionsTotal}
            hint={`${stats.data.completed} completed · ${stats.data.interrupted} interrupted · ${stats.data.failed} failed · error rate ${formatPercent(stats.data.errorRate)}`}
            tone={stats.data.errorRate > 0.05 ? 'bad' : 'neutral'}
          />
        </div>
      )}

      <div className={styles.grid}>
        <div className={styles.column}>
          <Card title="Throughput, last minute">
            <Sparkline
              points={history.map((p) => ({ time: p.time, value: p.bytesPerSecond }))}
              label="Total speed"
              format={formatSpeed}
            />
          </Card>

          {windows.length > 0 && (
            <Card title="Sliding windows">
              <DataTable
                caption="Aggregates of the last 5 seconds and the last minute, computed by the server"
                columns={windowColumns(windows)}
                rows={WINDOW_METRICS}
                rowKey={(m) => m.name}
              />
            </Card>
          )}
        </div>

        <Card
          title="Transfers in progress"
          actions={<Link to="/sessions?status=active">All active sessions</Link>}
        >
          {!current ? (
            <EmptyState title={waitingText} />
          ) : current.transfers.length === 0 ? (
            <EmptyState title="No transfers right now.">
              Start a download from the Android client or with curl.
            </EmptyState>
          ) : (
            <DataTable
              caption="Transfers in progress"
              columns={LIVE_COLUMNS}
              rows={current.transfers}
              rowKey={(s) => s.id}
            />
          )}
        </Card>
      </div>
    </>
  );
}
