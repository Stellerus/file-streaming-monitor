import { createStore } from 'jotai';
import { describe, expect, it } from 'vitest';
import type { MonitoringSnapshot } from '@/shared/api/types';
import { HISTORY_LENGTH, liveSnapshotAtom, recordSnapshotAtom, throughputHistoryAtom } from './live';

function snapshot(generatedAt: string, sampledAt: string, speed: number): MonitoringSnapshot {
  return {
    generatedAt,
    sampledAt,
    activeSessions: 0,
    totalBytesPerSecond: speed,
    transfers: [],
    windows: [],
  };
}

describe('recordSnapshotAtom', () => {
  it('adds one chart point per sample and ignores extra snapshots of the same sample', () => {
    const store = createStore();
    store.set(recordSnapshotAtom, snapshot('2026-12-04T10:00:01Z', '2026-12-04T10:00:01Z', 100));
    store.set(recordSnapshotAtom, snapshot('2026-12-04T10:00:01.4Z', '2026-12-04T10:00:01Z', 100)); // session change
    store.set(recordSnapshotAtom, snapshot('2026-12-04T10:00:02Z', '2026-12-04T10:00:02Z', 200));

    expect(store.get(throughputHistoryAtom).map((p) => p.bytesPerSecond)).toEqual([100, 200]);
    expect(store.get(liveSnapshotAtom)?.generatedAt).toBe('2026-12-04T10:00:02Z');
  });

  it('keeps only the last minute of points', () => {
    const store = createStore();
    for (let i = 0; i < HISTORY_LENGTH + 5; i++) {
      const at = new Date(Date.UTC(2026, 11, 4, 10, 0, i)).toISOString();
      store.set(recordSnapshotAtom, snapshot(at, at, i));
    }

    const history = store.get(throughputHistoryAtom);
    expect(history).toHaveLength(HISTORY_LENGTH);
    expect(history[0]?.bytesPerSecond).toBe(5);
  });
});
