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

/** Total throughput of the last 60 snapshots (about one minute) for the dashboard chart. */
export const throughputHistoryAtom = atom<ThroughputPoint[]>([]);

export const HISTORY_LENGTH = 60;

export const recordSnapshotAtom = atom(null, (get, set, snapshot: MonitoringSnapshot) => {
  set(liveSnapshotAtom, snapshot);
  const point = {
    time: Date.parse(snapshot.generatedAt) || Date.now(),
    bytesPerSecond: snapshot.totalBytesPerSecond,
  };
  set(throughputHistoryAtom, [...get(throughputHistoryAtom), point].slice(-HISTORY_LENGTH));
});
