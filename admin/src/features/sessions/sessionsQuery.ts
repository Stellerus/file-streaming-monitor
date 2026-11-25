import type { Session, SessionStatus } from '@/shared/api/types';

export type SessionSortKey =
  'startedAt' | 'fileName' | 'status' | 'bytesSent' | 'durationMs' | 'averageBytesPerSecond';
export type SortDirection = 'asc' | 'desc';

export interface SessionFilter {
  search: string;
  status: SessionStatus | 'all';
  sort: SessionSortKey;
  direction: SortDirection;
  page: number;
  pageSize: number;
}

export const DEFAULT_FILTER: SessionFilter = {
  search: '',
  status: 'all',
  sort: 'startedAt',
  direction: 'desc',
  page: 1,
  pageSize: 20,
};

export const PAGE_SIZES = [10, 20, 50, 100] as const;

const SORT_KEYS: readonly SessionSortKey[] = [
  'startedAt',
  'fileName',
  'status',
  'bytesSent',
  'durationMs',
  'averageBytesPerSecond',
];
const STATUSES: readonly string[] = ['all', 'active', 'completed', 'interrupted', 'failed'];

/** Search matches the file name, client id or transfer id (case-insensitive). */
export function matchesSearch(session: Session, search: string): boolean {
  const term = search.trim().toLowerCase();
  if (!term) return true;
  return [session.fileName, session.clientId, session.transferId].some((v) =>
    v?.toLowerCase().includes(term),
  );
}

function compare(a: Session, b: Session, key: SessionSortKey): number {
  const x = a[key];
  const y = b[key];
  if (typeof x === 'number' && typeof y === 'number') return x - y;
  return String(x).localeCompare(String(y), 'en', { sensitivity: 'base' });
}

export interface SessionPage {
  rows: Session[];
  matched: number;
  pageCount: number;
  page: number;
}

/** Filter → sort → paginate. Pure function, so the table, the URL and the tests agree on the result. */
export function applySessionFilter(sessions: readonly Session[], filter: SessionFilter): SessionPage {
  const matched = sessions.filter(
    (s) => (filter.status === 'all' || s.status === filter.status) && matchesSearch(s, filter.search),
  );
  const sign = filter.direction === 'asc' ? 1 : -1;
  const sorted = [...matched].sort(
    (a, b) => sign * compare(a, b, filter.sort) || b.startedAt.localeCompare(a.startedAt),
  );
  const pageCount = Math.max(1, Math.ceil(sorted.length / filter.pageSize));
  const page = Math.min(Math.max(1, filter.page), pageCount);
  const start = (page - 1) * filter.pageSize;
  return { rows: sorted.slice(start, start + filter.pageSize), matched: sorted.length, pageCount, page };
}

/** Reads the filter from the URL (?q=&status=&sort=&dir=&page=&size=) so filtered views can be bookmarked. */
export function filterFromParams(params: URLSearchParams): SessionFilter {
  const sort = params.get('sort') as SessionSortKey | null;
  const status = params.get('status');
  const size = Number(params.get('size'));
  const page = Number(params.get('page'));
  return {
    search: params.get('q') ?? '',
    status: status && STATUSES.includes(status) ? (status as SessionFilter['status']) : DEFAULT_FILTER.status,
    sort: sort && SORT_KEYS.includes(sort) ? sort : DEFAULT_FILTER.sort,
    direction:
      params.get('dir') === 'asc' ? 'asc' : params.get('dir') === 'desc' ? 'desc' : DEFAULT_FILTER.direction,
    page: Number.isInteger(page) && page > 0 ? page : 1,
    pageSize: (PAGE_SIZES as readonly number[]).includes(size) ? size : DEFAULT_FILTER.pageSize,
  };
}

export function filterToParams(filter: SessionFilter): URLSearchParams {
  const params = new URLSearchParams();
  if (filter.search) params.set('q', filter.search);
  if (filter.status !== DEFAULT_FILTER.status) params.set('status', filter.status);
  if (filter.sort !== DEFAULT_FILTER.sort) params.set('sort', filter.sort);
  if (filter.direction !== DEFAULT_FILTER.direction) params.set('dir', filter.direction);
  if (filter.page !== 1) params.set('page', String(filter.page));
  if (filter.pageSize !== DEFAULT_FILTER.pageSize) params.set('size', String(filter.pageSize));
  return params;
}
