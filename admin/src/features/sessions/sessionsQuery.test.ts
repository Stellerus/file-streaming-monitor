import { describe, expect, it } from 'vitest';
import type { Session } from '@/shared/api/types';
import { applySessionFilter, DEFAULT_FILTER, filterFromParams, filterToParams } from './sessionsQuery';

function session(i: number, patch: Partial<Session> = {}): Session {
  return {
    id: `s${i}`,
    fileName: `file-${i}.bin`,
    clientId: null,
    transferId: null,
    status: 'completed',
    statusCode: 200,
    errorCode: null,
    rangeStart: null,
    rangeEnd: null,
    bytesExpected: i * 100,
    bytesSent: i * 100,
    startedAt: `2026-11-24T10:${String(i).padStart(2, '0')}:00Z`,
    endedAt: null,
    durationMs: i * 1000,
    averageBytesPerSecond: 100,
    currentBytesPerSecond: 0,
    ...patch,
  };
}

const sessions = [
  session(1, { fileName: 'lecture.mp4', clientId: 'android-1' }),
  session(2, { status: 'failed', bytesSent: 0 }),
  session(3, { transferId: 'dl-42' }),
  session(4),
  session(5, { status: 'failed', bytesSent: 0 }),
];

describe('applySessionFilter', () => {
  it('sorts newest first by default', () => {
    expect(applySessionFilter(sessions, DEFAULT_FILTER).rows.map((s) => s.id)).toEqual([
      's5',
      's4',
      's3',
      's2',
      's1',
    ]);
  });

  it('searches file name, client id and transfer id', () => {
    expect(
      applySessionFilter(sessions, { ...DEFAULT_FILTER, search: 'ANDROID' }).rows.map((s) => s.id),
    ).toEqual(['s1']);
    expect(
      applySessionFilter(sessions, { ...DEFAULT_FILTER, search: 'dl-42' }).rows.map((s) => s.id),
    ).toEqual(['s3']);
  });

  it('filters by status and sorts by a numeric column', () => {
    const page = applySessionFilter(sessions, {
      ...DEFAULT_FILTER,
      status: 'completed',
      sort: 'bytesSent',
      direction: 'asc',
    });
    expect(page.rows.map((s) => s.id)).toEqual(['s1', 's3', 's4']);
    expect(page.matched).toBe(3);
  });

  it('paginates and clamps a page number that is too large', () => {
    const page = applySessionFilter(sessions, { ...DEFAULT_FILTER, pageSize: 2, page: 9 });
    expect(page.pageCount).toBe(3);
    expect(page.page).toBe(3);
    expect(page.rows.map((s) => s.id)).toEqual(['s1']);
  });
});

describe('URL parameters', () => {
  it('round-trips a filter and ignores invalid values', () => {
    const filter = {
      ...DEFAULT_FILTER,
      search: 'mp4',
      status: 'failed' as const,
      sort: 'durationMs' as const,
      direction: 'asc' as const,
      page: 2,
      pageSize: 50,
    };
    expect(filterFromParams(filterToParams(filter))).toEqual(filter);
    expect(filterFromParams(new URLSearchParams('status=bogus&sort=hack&size=7&page=-1'))).toEqual(
      DEFAULT_FILTER,
    );
  });
});
