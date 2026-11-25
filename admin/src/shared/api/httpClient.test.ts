import { describe, expect, it, vi } from 'vitest';
import { ApiError } from './ApiError';
import { HttpClient } from './httpClient';

function jsonResponse(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json', ...headers },
  });
}

function client(fetchImpl: typeof fetch, token: string | null = 'secret-token') {
  return new HttpClient({ baseUrl: 'http://api.test', getToken: () => token, fetchImpl });
}

describe('HttpClient', () => {
  it('sends the bearer token and query parameters, skipping empty ones', async () => {
    const fetchImpl = vi.fn(async () => jsonResponse(200, [{ id: '1' }]));
    const http = client(fetchImpl as unknown as typeof fetch);

    const response = await http.request<{ id: string }[]>('/api/admin/sessions', {
      query: { limit: 10, status: undefined, q: '' },
    });

    expect(response.data).toEqual([{ id: '1' }]);
    const [url, init] = fetchImpl.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe('http://api.test/api/admin/sessions?limit=10');
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer secret-token');
  });

  it('turns a Problem Details response into an ApiError with the code', async () => {
    const fetchImpl = vi.fn(async () =>
      jsonResponse(404, { title: 'Session not found', status: 404, code: 'session_not_found' }),
    );
    const http = client(fetchImpl as unknown as typeof fetch);

    await expect(http.request('/api/admin/sessions/x')).rejects.toMatchObject({
      kind: 'http',
      status: 404,
      code: 'session_not_found',
    });
  });

  it('notifies global listeners about failures unless the call is silent', async () => {
    const fetchImpl = vi.fn(async () =>
      jsonResponse(401, { title: 'Unauthorized', status: 401, code: 'unauthorized' }),
    );
    const http = client(fetchImpl as unknown as typeof fetch);
    const listener = vi.fn();
    http.onError(listener);

    await expect(http.request('/api/admin/stats')).rejects.toBeInstanceOf(ApiError);
    await expect(http.request('/api/admin/stats', { silent: true })).rejects.toBeInstanceOf(ApiError);

    expect(listener).toHaveBeenCalledTimes(1);
    expect((listener.mock.calls[0] as unknown as [ApiError])[0].status).toBe(401);
  });

  it('reports a network failure as kind "network"', async () => {
    const fetchImpl = vi.fn(async () => {
      throw new TypeError('Failed to fetch');
    });
    const http = client(fetchImpl as unknown as typeof fetch);

    await expect(http.request('/api/files')).rejects.toMatchObject({ kind: 'network', status: 0 });
  });

  it('uses an explicit token instead of the stored one (sign-in check)', async () => {
    const fetchImpl = vi.fn(async () => jsonResponse(200, { enabled: true }));
    const http = client(fetchImpl as unknown as typeof fetch, null);

    await http.request('/api/admin/monitoring', { token: 'candidate' });

    const [, init] = fetchImpl.mock.calls[0] as unknown as [string, RequestInit];
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer candidate');
  });
});
