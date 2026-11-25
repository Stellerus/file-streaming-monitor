import { useEffect, useMemo, useRef, useState } from 'react';
import { useAtomValue } from 'jotai';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '@/app/services';
import {
  applySessionFilter,
  filterFromParams,
  filterToParams,
  PAGE_SIZES,
  type SessionFilter,
  type SessionSortKey,
} from '@/features/sessions/sessionsQuery';
import { useAsync } from '@/shared/hooks/useAsync';
import { useInterval } from '@/shared/hooks/useInterval';
import { liveSnapshotAtom, liveStatusAtom } from '@/shared/state/live';
import { formatBytes, formatDateTime, formatDuration, formatSpeed } from '@/shared/lib/format';
import type { Session } from '@/shared/api/types';
import {
  Button,
  Card,
  DataTable,
  EmptyState,
  ErrorState,
  PageHeader,
  Pagination,
  Select,
  Skeleton,
  StatusBadge,
  TextField,
  type Column,
  type SelectOption,
} from '@/shared/ui';
import styles from './SessionsPage.module.css';

/** The newest sessions are loaded once (up to the API maximum) and filtered, sorted and paged in the browser. */
const LOAD_LIMIT = 1000;

/** While transfers are running, their byte counts and durations are refreshed this often. */
const ACTIVE_REFRESH_MS = 5000;

const COLUMNS: readonly Column<Session, SessionSortKey>[] = [
  {
    key: 'startedAt',
    header: 'Started',
    render: (s) => formatDateTime(s.startedAt),
    sortable: true,
    hideOnMobile: true,
  },
  {
    key: 'fileName',
    header: 'File',
    render: (s) => <span className={styles.file}>{s.fileName}</span>,
    sortable: true,
  },
  { key: 'status', header: 'Status', render: (s) => <StatusBadge status={s.status} />, sortable: true },
  {
    key: 'bytesSent',
    header: 'Sent',
    render: (s) => formatBytes(s.bytesSent),
    sortable: true,
    align: 'right',
  },
  {
    key: 'durationMs',
    header: 'Duration',
    render: (s) => formatDuration(s.durationMs),
    sortable: true,
    align: 'right',
    hideOnMobile: true,
  },
  {
    key: 'averageBytesPerSecond',
    header: 'Avg speed',
    render: (s) => formatSpeed(s.averageBytesPerSecond),
    sortable: true,
    align: 'right',
    hideOnMobile: true,
  },
];

const STATUS_OPTIONS: readonly SelectOption<SessionFilter['status']>[] = [
  { value: 'all', label: 'All statuses' },
  { value: 'active', label: 'Active' },
  { value: 'completed', label: 'Completed' },
  { value: 'interrupted', label: 'Interrupted' },
  { value: 'failed', label: 'Failed' },
];

const SIZE_OPTIONS: readonly SelectOption<string>[] = PAGE_SIZES.map((n) => ({
  value: String(n),
  label: `${n} per page`,
}));

/** W2 Sessions (US-4.2): search, status filter, sortable columns, pagination; filter state lives in the URL. */
export function SessionsPage() {
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const filter = useMemo(() => filterFromParams(params), [params]);
  const sessions = useAsync((signal) => api.listSessions({ limit: LOAD_LIMIT }, signal), []);

  const view = useMemo(() => applySessionFilter(sessions.data?.items ?? [], filter), [sessions.data, filter]);

  // Automatic refresh from the live stream (no extra polling when nothing runs): the list reloads when a transfer
  // starts or ends, and every few seconds while transfers are running. Only while the stream is connected, so an
  // unreachable server does not produce a notification every few seconds.
  const snapshot = useAtomValue(liveSnapshotAtom);
  const liveStatus = useAtomValue(liveStatusAtom);
  const activeKey = (snapshot?.transfers ?? [])
    .map((t) => t.id)
    .sort()
    .join(',');
  const lastActiveKey = useRef(activeKey);
  const { reload } = sessions;
  useEffect(() => {
    if (activeKey === lastActiveKey.current) return;
    lastActiveKey.current = activeKey;
    reload();
  }, [activeKey, reload]);
  useInterval(reload, liveStatus === 'live' && activeKey !== '' ? ACTIVE_REFRESH_MS : null);

  // The Refresh button shows a spinner only for a refresh the administrator asked for.
  const [manualRefresh, setManualRefresh] = useState(false);
  useEffect(() => {
    if (!sessions.loading) setManualRefresh(false);
  }, [sessions.loading]);

  const update = (change: Partial<SessionFilter>) => {
    // Changing anything but the page goes back to page 1.
    const next = { ...filter, page: 1, ...change };
    setParams(filterToParams(next), { replace: true });
  };

  const onSort = (key: SessionSortKey) =>
    update({ sort: key, direction: filter.sort === key && filter.direction === 'desc' ? 'asc' : 'desc' });

  return (
    <>
      <PageHeader
        title="Sessions"
        description="Every delivery of a file (a whole file or one byte range) with its metrics. Updates by itself while transfers are running."
        actions={
          <Button
            variant="secondary"
            onClick={() => {
              setManualRefresh(true);
              reload();
            }}
            loading={manualRefresh && sessions.loading && !!sessions.data}
          >
            Refresh
          </Button>
        }
      />

      <Card>
        <form className={styles.toolbar} role="search" onSubmit={(event) => event.preventDefault()}>
          <TextField
            label="Search"
            type="search"
            placeholder="File name, client or transfer id"
            value={filter.search}
            onChange={(event) => update({ search: event.target.value })}
            className={styles.search}
          />
          <Select
            label="Status"
            value={filter.status}
            options={STATUS_OPTIONS}
            onChange={(status) => update({ status })}
          />
          <Select
            label="Page size"
            value={String(filter.pageSize)}
            options={SIZE_OPTIONS}
            onChange={(size) => update({ pageSize: Number(size) })}
          />
        </form>

        {sessions.error && !sessions.data ? (
          <ErrorState error={sessions.error} onRetry={sessions.reload} />
        ) : !sessions.data ? (
          <Skeleton lines={8} label="Loading sessions…" />
        ) : view.matched === 0 ? (
          <EmptyState
            title={sessions.data.items.length === 0 ? 'No sessions yet.' : 'No sessions match the filter.'}
          >
            {sessions.data.items.length === 0
              ? 'Download a file to create the first session.'
              : 'Change the search or the status.'}
          </EmptyState>
        ) : (
          <>
            <DataTable
              caption="Transfer sessions"
              columns={COLUMNS}
              rows={view.rows}
              rowKey={(s) => s.id}
              sort={{ key: filter.sort, direction: filter.direction }}
              onSortChange={onSort}
              onRowClick={(s) => navigate(`/sessions/${s.id}`)}
              rowLabel={(s) => `Open session for ${s.fileName}, ${s.status}`}
            />
            <Pagination
              page={view.page}
              pageCount={view.pageCount}
              onPageChange={(page) => setParams(filterToParams({ ...filter, page }), { replace: true })}
              summary={`${view.matched} of ${sessions.data.total} sessions`}
            />
          </>
        )}
      </Card>
    </>
  );
}
