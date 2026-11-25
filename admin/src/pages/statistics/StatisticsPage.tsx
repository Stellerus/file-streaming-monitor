import { useState, type FormEvent } from 'react';
import { api } from '@/app/services';
import { ApiError } from '@/shared/api/ApiError';
import { useAsync } from '@/shared/hooks/useAsync';
import { formatBytes, formatPercent } from '@/shared/lib/format';
import { hasErrors, validatePeriod, type PeriodErrors } from '@/shared/lib/validation';
import {
  Button,
  Card,
  EmptyState,
  ErrorState,
  PageHeader,
  SkeletonTiles,
  StatTile,
  TextField,
} from '@/shared/ui';
import styles from './StatisticsPage.module.css';

/** What each error code means for the administrator (error taxonomy of the API documentation). */
const ERROR_HINTS: Record<string, string> = {
  file_not_found: 'Clients asked for files that are not in the catalog (removed or renamed files).',
  invalid_file_name: 'Requests with path separators or hidden names — possible probing of the server.',
  range_not_satisfiable: 'Resumes beyond the end of a file — usually a client with an outdated partial file.',
  server_error: 'Unexpected server failures — check the server log.',
};

interface Period {
  from?: string;
  to?: string;
}

function toIso(local: string): string | undefined {
  return local ? new Date(local).toISOString() : undefined;
}

function localInput(date: Date): string {
  const shifted = new Date(date.getTime() - date.getTimezoneOffset() * 60_000);
  return shifted.toISOString().slice(0, 16);
}

/** W4 Statistics (US-4.3): error frequency by type for a chosen period. */
export function StatisticsPage() {
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [errors, setErrors] = useState<PeriodErrors>({});
  const [period, setPeriod] = useState<Period>({});
  const stats = useAsync((signal) => api.getStats(period, signal), [period.from, period.to]);

  function apply(event?: FormEvent<HTMLFormElement>, range?: { from: string; to: string }) {
    event?.preventDefault();
    const f = range?.from ?? from;
    const t = range?.to ?? to;
    const found = validatePeriod(f, t);
    setErrors(found);
    if (hasErrors(found)) return;
    setPeriod({ from: toIso(f), to: toIso(t) });
  }

  function quick(hours: number | null) {
    const now = new Date();
    const range =
      hours === null
        ? { from: '', to: '' }
        : { from: localInput(new Date(now.getTime() - hours * 3_600_000)), to: '' };
    setFrom(range.from);
    setTo(range.to);
    apply(undefined, range);
  }

  const data = stats.data;
  const errorRows = Object.entries(data?.errorsByType ?? {}).sort((a, b) => b[1] - a[1]);
  const maxCount = Math.max(1, ...errorRows.map(([, count]) => count));

  return (
    <>
      <PageHeader title="Statistics" description="Sessions and errors for a period (by start time)." />

      <Card title="Period">
        <form className={styles.form} onSubmit={apply} noValidate>
          <TextField
            label="From"
            type="datetime-local"
            value={from}
            onChange={(e) => setFrom(e.target.value)}
            error={errors.from}
          />
          <TextField
            label="To"
            type="datetime-local"
            value={to}
            onChange={(e) => setTo(e.target.value)}
            error={errors.to}
          />
          <Button type="submit">Show</Button>
        </form>
        <div className={styles.quick} role="group" aria-label="Quick periods">
          <Button variant="ghost" size="s" onClick={() => quick(1)}>
            Last hour
          </Button>
          <Button variant="ghost" size="s" onClick={() => quick(24)}>
            Last 24 hours
          </Button>
          <Button variant="ghost" size="s" onClick={() => quick(null)}>
            All time
          </Button>
        </div>
      </Card>

      <div className={styles.results}>
        {stats.error && !data ? (
          <ErrorState
            error={stats.error}
            onRetry={stats.reload}
            title={
              stats.error instanceof ApiError && stats.error.status === 400
                ? 'The period is not valid'
                : undefined
            }
          />
        ) : !data ? (
          <SkeletonTiles />
        ) : (
          <>
            <div className={styles.tiles}>
              <StatTile label="Sessions" value={data.sessionsTotal} hint={`${data.activeSessions} active`} />
              <StatTile label="Completed" value={data.completed} />
              <StatTile label="Interrupted" value={data.interrupted} hint="pause, cancel or network drop" />
              <StatTile label="Failed" value={data.failed} tone={data.failed > 0 ? 'bad' : 'good'} />
              <StatTile
                label="Error rate"
                value={formatPercent(data.errorRate)}
                tone={data.errorRate > 0.05 ? 'bad' : 'good'}
              />
              <StatTile label="Data sent" value={formatBytes(data.bytesSentTotal)} />
            </div>

            <Card title="Errors by type" className={styles.errors}>
              {errorRows.length === 0 ? (
                <EmptyState title="No failed sessions in this period." />
              ) : (
                <ul className={styles.bars}>
                  {errorRows.map(([code, count]) => (
                    <li key={code}>
                      <div className={styles.barHead}>
                        <code>{code}</code>
                        <strong>{count}</strong>
                      </div>
                      <meter
                        min={0}
                        max={maxCount}
                        value={count}
                        className={styles.meter}
                        aria-label={`${code}: ${count}`}
                      />
                      <p className={styles.hint}>
                        {ERROR_HINTS[code] ?? 'See the error taxonomy in the API documentation.'}
                      </p>
                    </li>
                  ))}
                </ul>
              )}
            </Card>
          </>
        )}
      </div>
    </>
  );
}
