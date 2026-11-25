import { useAtomValue } from 'jotai';
import { Link } from 'react-router-dom';
import { api } from '@/app/services';
import { useAsync } from '@/shared/hooks/useAsync';
import { useInterval } from '@/shared/hooks/useInterval';
import { formatBytes, formatPercent, formatSpeed, progressFraction } from '@/shared/lib/format';
import { liveSnapshotAtom, liveStatusAtom, throughputHistoryAtom } from '@/shared/state/live';
import type { Session } from '@/shared/api/types';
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

/** W1 Dashboard (US-4.1): live load from the event stream + totals from /api/admin/stats every 10 s. */
export function DashboardPage() {
  const snapshot = useAtomValue(liveSnapshotAtom);
  const liveStatus = useAtomValue(liveStatusAtom);
  const history = useAtomValue(throughputHistoryAtom);
  const stats = useAsync((signal) => api.getStats({}, signal), []);

  useInterval(stats.reload, 10_000);

  return (
    <>
      <PageHeader
        title="Dashboard"
        description="Live server load (updated every second) and totals since the server started."
      />

      {stats.error && !stats.data ? (
        <ErrorState error={stats.error} onRetry={stats.reload} />
      ) : !stats.data ? (
        <SkeletonTiles />
      ) : (
        <div className={styles.tiles}>
          <StatTile
            label="Active transfers"
            value={snapshot?.activeSessions ?? stats.data.activeSessions}
            hint={liveStatus === 'live' ? 'live' : 'from statistics'}
          />
          <StatTile
            label="Total speed"
            value={formatSpeed(snapshot?.totalBytesPerSecond ?? stats.data.totalBytesPerSecond)}
          />
          <StatTile
            label="Sessions"
            value={stats.data.sessionsTotal}
            hint={`${stats.data.completed} completed · ${stats.data.interrupted} interrupted`}
          />
          <StatTile
            label="Error rate"
            value={formatPercent(stats.data.errorRate)}
            hint={`${stats.data.failed} failed`}
            tone={stats.data.errorRate > 0.05 ? 'bad' : 'good'}
          />
        </div>
      )}

      <div className={styles.grid}>
        <Card title="Throughput, last minute">
          <Sparkline
            points={history.map((p) => ({ time: p.time, value: p.bytesPerSecond }))}
            label="Total speed"
            format={formatSpeed}
          />
        </Card>

        <Card
          title="Transfers in progress"
          actions={<Link to="/sessions?status=active">All active sessions</Link>}
        >
          {!snapshot ? (
            <EmptyState
              title={
                liveStatus === 'reconnecting'
                  ? 'Waiting for the live stream…'
                  : 'Connecting to the live stream…'
              }
            />
          ) : snapshot.transfers.length === 0 ? (
            <EmptyState title="No transfers right now.">
              Start a download from the Android client or with curl.
            </EmptyState>
          ) : (
            <DataTable
              caption="Transfers in progress"
              columns={LIVE_COLUMNS}
              rows={snapshot.transfers}
              rowKey={(s) => s.id}
            />
          )}
        </Card>
      </div>
    </>
  );
}
