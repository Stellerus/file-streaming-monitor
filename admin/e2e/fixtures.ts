import type { Page, Route } from '@playwright/test';

export const TOKEN = 'test-admin-token-123';

const files = [
  {
    name: 'lecture-01.mp4',
    sizeBytes: 52428800,
    contentType: 'video/mp4',
    modifiedAt: '2026-11-20T09:30:00+00:00',
  },
  {
    name: 'syllabus.pdf',
    sizeBytes: 482113,
    contentType: 'application/pdf',
    modifiedAt: '2026-11-18T14:05:12+00:00',
  },
];

function session(i: number, fileName: string, status: 'completed' | 'failed' | 'interrupted' | 'active') {
  const started = new Date(Date.UTC(2026, 10, 24, 10, 0, 0) - i * 60_000).toISOString();
  return {
    id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
    fileName,
    clientId: 'c_4be1a09f3d27',
    transferId: `dl-${i}`,
    status,
    statusCode: status === 'failed' ? 404 : status === 'active' ? null : 200,
    errorCode: status === 'failed' ? 'file_not_found' : null,
    rangeStart: null,
    rangeEnd: null,
    bytesExpected: status === 'failed' ? 0 : 1000 * (i + 1),
    bytesSent: status === 'failed' ? 0 : 1000 * (i + 1),
    startedAt: started,
    endedAt: status === 'active' ? null : started,
    durationMs: 1000 * (i + 1),
    averageBytesPerSecond: 1000,
    currentBytesPerSecond: status === 'active' ? 2_000_000 : 0,
  };
}

export const sessions = [
  session(0, 'archive.zip', 'active'),
  ...Array.from({ length: 24 }, (_, i) =>
    session(
      i + 1,
      i % 4 === 0 ? `missing-${i}.mp4` : files[i % 2]!.name,
      i % 4 === 0 ? 'failed' : 'completed',
    ),
  ),
];

export interface MockApi {
  /** Makes every later admin request answer 401, as if the token was changed on the server. */
  expireToken(): void;
}

const problem = (route: Route, status: number, title: string, code: string) =>
  route.fulfill({
    status,
    contentType: 'application/problem+json',
    body: JSON.stringify({ title, status, code }),
  });

/** Mocks the File Streaming Monitor API (docs/api/reference/openapi.yaml) for one page. */
export async function mockApi(page: Page): Promise<MockApi> {
  let validToken = TOKEN;

  // Errors in the page (a crash before the first render leaves a blank page) are printed with the test output.
  page.on('pageerror', (error) => console.error(`[page error] ${error.message}`));
  page.on('console', (message) => {
    if (message.type() === 'error') console.error(`[browser console] ${message.text()}`);
  });

  // Live stream: page.route() can only answer with a complete response, so a mocked SSE stream ends at once and
  // the app correctly switches to "Reconnecting…". A fake EventSource keeps the connection open and sends one
  // snapshot, as the real server does every second.
  await page.addInitScript((transfer) => {
    class FakeEventSource extends EventTarget {
      static readonly CONNECTING = 0;
      static readonly OPEN = 1;
      static readonly CLOSED = 2;
      readonly url: string;
      readonly withCredentials = false;
      readyState = 0;
      onopen: ((event: Event) => void) | null = null;
      onmessage: ((event: MessageEvent) => void) | null = null;
      onerror: ((event: Event) => void) | null = null;

      constructor(url: string | URL) {
        super();
        this.url = String(url);
        const state = window as unknown as { __streamsOpened?: number; __streamFailures?: number };
        state.__streamsOpened = (state.__streamsOpened ?? 0) + 1;
        if ((state.__streamFailures ?? 0) > 0) {
          // Like a reconnection answered with HTTP 502 by the proxy: the browser closes the EventSource for good.
          state.__streamFailures = (state.__streamFailures ?? 0) - 1;
          setTimeout(() => {
            this.readyState = 2;
            const error = new Event('error');
            this.onerror?.(error);
            this.dispatchEvent(error);
          }, 50);
          return;
        }
        // Like the real server: a snapshot at once, then one per second until the stream is closed.
        const send = () => {
          if (this.readyState === 2) return;
          this.readyState = 1;
          const now = new Date().toISOString();
          const snapshot = {
            generatedAt: now,
            sampledAt: now,
            activeSessions: 1,
            totalBytesPerSecond: 2_000_000,
            transfers: [transfer],
            windows: [
              {
                seconds: 5,
                coveredSeconds: 5,
                bytesSent: 10_000_000,
                averageBytesPerSecond: 2_000_000,
                peakBytesPerSecond: 2_100_000,
                p95SessionBytesPerSecond: 2_050_000,
                peakActiveSessions: 1,
                sessionsStarted: 0,
                completed: 0,
                interrupted: 0,
                failed: 0,
                errorRate: 0,
              },
              {
                seconds: 60,
                coveredSeconds: 60,
                bytesSent: 90_000_000,
                averageBytesPerSecond: 1_500_000,
                peakBytesPerSecond: 2_100_000,
                p95SessionBytesPerSecond: 2_050_000,
                peakActiveSessions: 2,
                sessionsStarted: 10,
                completed: 9,
                interrupted: 0,
                failed: 1,
                errorRate: 0.1,
              },
            ],
          };
          this.dispatchEvent(new MessageEvent('snapshot', { data: JSON.stringify(snapshot) }));
          setTimeout(send, 1000);
        };
        setTimeout(send, 50);
      }

      close(): void {
        this.readyState = 2;
      }
    }
    (window as unknown as { EventSource: unknown }).EventSource = FakeEventSource;
  }, sessions[0]);

  // Only real API paths. A glob such as "**/api/**" would also catch the dev server's source modules
  // (/src/shared/api/*.ts) and break the app before it renders.
  await page.route(
    (url) => url.pathname.startsWith('/api/'),
    async (route) => {
      const url = new URL(route.request().url());
      const path = url.pathname;

      if (path === '/api/files') return route.fulfill({ json: files });

      const auth =
        route.request().headers()['authorization']?.replace('Bearer ', '') ??
        url.searchParams.get('access_token');
      if (auth !== validToken) return problem(route, 401, 'Unauthorized', 'unauthorized');

      if (path === '/api/admin/monitoring') return route.fulfill({ json: { enabled: true } });
      if (path === '/api/admin/monitoring/stream') {
        const snapshot = {
          generatedAt: new Date().toISOString(),
          sampledAt: new Date().toISOString(),
          activeSessions: 1,
          totalBytesPerSecond: 2_000_000,
          transfers: [sessions[0]],
          windows: [
            {
              seconds: 5,
              coveredSeconds: 5,
              bytesSent: 10_000_000,
              averageBytesPerSecond: 2_000_000,
              peakBytesPerSecond: 2_100_000,
              p95SessionBytesPerSecond: 2_050_000,
              peakActiveSessions: 1,
              sessionsStarted: 0,
              completed: 0,
              interrupted: 0,
              failed: 0,
              errorRate: 0,
            },
            {
              seconds: 60,
              coveredSeconds: 60,
              bytesSent: 90_000_000,
              averageBytesPerSecond: 1_500_000,
              peakBytesPerSecond: 2_100_000,
              p95SessionBytesPerSecond: 2_050_000,
              peakActiveSessions: 2,
              sessionsStarted: 10,
              completed: 9,
              interrupted: 0,
              failed: 1,
              errorRate: 0.1,
            },
          ],
        };
        return route.fulfill({
          contentType: 'text/event-stream',
          body: `retry: 2000\n\nid: 1\nevent: snapshot\ndata: ${JSON.stringify(snapshot)}\n\n`,
        });
      }
      if (path === '/api/admin/stats') {
        return route.fulfill({
          json: {
            generatedAt: new Date().toISOString(),
            from: null,
            to: null,
            activeSessions: 1,
            totalBytesPerSecond: 2_000_000,
            sessionsTotal: sessions.length,
            completed: 18,
            interrupted: 0,
            failed: 6,
            errorRate: 0.25,
            bytesSentTotal: 123_456,
            errorsByType: { file_not_found: 6 },
          },
        });
      }
      if (path === '/api/admin/sessions') {
        return route.fulfill({ json: sessions, headers: { 'X-Total-Count': String(sessions.length) } });
      }
      const match = /^\/api\/admin\/sessions\/(.+)$/.exec(path);
      if (match) {
        const found = sessions.find((s) => s.id === match[1]);
        return found
          ? route.fulfill({ json: found })
          : problem(route, 404, 'Session not found', 'session_not_found');
      }
      return problem(route, 404, 'Not Found', 'not_found');
    },
  );

  return {
    expireToken: () => {
      validToken = 'changed-on-the-server';
    },
  };
}

export async function signIn(page: Page): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Administrator token').fill(TOKEN);
  await page.getByRole('button', { name: 'Sign in' }).click();
}
