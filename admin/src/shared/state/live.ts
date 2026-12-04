import { atom } from 'jotai';
import type { MonitoringSnapshot } from '@/shared/api/types';

export type LiveStatus = 'connecting' | 'live' | 'reconnecting' | 'off';

export interface ThroughputPoint {
  time: number;
  bytesPerSecond: number;
}

/** Latest snapshot of the live stream, shared by the dashboard and the header indicator. */
export const liveSnapshotAtom = atom<MonitoringSnapshot | null>(null);
export const liveStatusAtom = atom<LiveStatus>('off');

/** Total throughput of the last 60 one-second samples (about one minute) for the dashboard chart. */
export const throughputHistoryAtom = atom<ThroughputPoint[]>([]);

export const HISTORY_LENGTH = 60;

export const recordSnapshotAtom = atom(null, (get, set, snapshot: MonitoringSnapshot) => {
  set(liveSnapshotAtom, snapshot);
  // One chart point per sample: extra snapshots after a session change and the repeated latest snapshot after a
  // reconnect carry a sample that is already on the chart.
  const time = Date.parse(snapshot.sampledAt ?? snapshot.generatedAt) || Date.now();
  const history = get(throughputHistoryAtom);
  const last = history[history.length - 1];
  if (last && time <= last.time) return;
  set(
    throughputHistoryAtom,
    [...history, { time, bytesPerSecond: snapshot.totalBytesPerSecond }].slice(-HISTORY_LENGTH),
  );
});
