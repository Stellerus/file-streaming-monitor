import { ApiError } from './ApiError';
import type { Problem } from './types';

export type ResponseType = 'json' | 'blob' | 'text' | 'none';

export interface RequestOptions {
  method?: 'GET' | 'PUT' | 'POST' | 'DELETE';
  query?: Record<string, string | number | boolean | null | undefined>;
  body?: unknown;
  responseType?: ResponseType;
  /** Use another token than the stored one (sign-in check). */
  token?: string | null;
  signal?: AbortSignal;
  /** Do not notify the global error listeners (the caller shows the error itself). */
  silent?: boolean;
  timeoutMs?: number;
}

export interface HttpResponse<T> {
  data: T;
  status: number;
  headers: Headers;
}

export type ErrorListener = (error: ApiError, path: string) => void;

export interface HttpClientConfig {
  baseUrl: string;
  getToken: () => string | null;
  fetchImpl?: typeof fetch;
  timeoutMs?: number;
}

/**
 * Centralised request handling: base URL, bearer token, JSON, timeouts, Problem Details parsing and global
 * error listeners (the equivalent of an HTTP interceptor). All API calls of the SPA go through here.
 */
export class HttpClient {
  private readonly config: HttpClientConfig;
  private readonly listeners = new Set<ErrorListener>();

  constructor(config: HttpClientConfig) {
    this.config = config;
  }

  /** Registers a global error listener; returns a function that removes it. */
  onError(listener: ErrorListener): () => void {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  }

  url(path: string, query?: RequestOptions['query']): string {
    const params = new URLSearchParams();
    for (const [key, value] of Object.entries(query ?? {})) {
      if (value !== undefined && value !== null && value !== '') params.set(key, String(value));
    }
    const qs = params.toString();
    return `${this.config.baseUrl}${path}${qs ? `?${qs}` : ''}`;
  }

  async request<T>(path: string, options: RequestOptions = {}): Promise<HttpResponse<T>> {
    const { method = 'GET', body, responseType = 'json', silent = false } = options;
    const token = options.token !== undefined ? options.token : this.config.getToken();
    const headers: Record<string, string> = { Accept: 'application/json, application/problem+json' };
    if (token) headers.Authorization = `Bearer ${token}`;
    if (body !== undefined) headers['Content-Type'] = 'application/json';

    const controller = new AbortController();
    const timeoutMs = options.timeoutMs ?? this.config.timeoutMs ?? 15_000;
    let timedOut = false;
    const timer = setTimeout(() => {
      timedOut = true;
      controller.abort();
    }, timeoutMs);
    const onAbort = () => controller.abort();
    options.signal?.addEventListener('abort', onAbort);

    const fetchImpl = this.config.fetchImpl ?? fetch;
    try {
      let response: Response;
      try {
        response = await fetchImpl(this.url(path, options.query), {
          method,
          headers,
          body: body === undefined ? undefined : JSON.stringify(body),
          signal: controller.signal,
        });
      } catch {
        if (options.signal?.aborted) throw new ApiError('aborted', 0, null, 'Request aborted');
        if (timedOut) throw new ApiError('timeout', 0, null, `Timeout after ${timeoutMs} ms`);
        throw new ApiError('network', 0, null, 'Network error');
      }

      if (!response.ok) {
        const problem = await readProblem(response);
        throw new ApiError('http', response.status, problem, problem?.title ?? `HTTP ${response.status}`);
      }

      return {
        data: (await readBody(response, responseType)) as T,
        status: response.status,
        headers: response.headers,
      };
    } catch (error) {
      if (error instanceof ApiError && !silent && error.kind !== 'aborted') {
        this.listeners.forEach((listener) => listener(error, path));
      }
      throw error;
    } finally {
      clearTimeout(timer);
      options.signal?.removeEventListener('abort', onAbort);
    }
  }
}

async function readProblem(response: Response): Promise<Problem | null> {
  try {
    const text = await response.text();
    if (!text) return null;
    const parsed: unknown = JSON.parse(text);
    return typeof parsed === 'object' && parsed !== null ? (parsed as Problem) : null;
  } catch {
    return null;
  }
}

async function readBody(response: Response, type: ResponseType): Promise<unknown> {
  switch (type) {
    case 'none':
      return undefined;
    case 'blob':
      return response.blob();
    case 'text':
      return response.text();
    case 'json': {
      const text = await response.text();
      return text ? (JSON.parse(text) as unknown) : undefined;
    }
  }
}
