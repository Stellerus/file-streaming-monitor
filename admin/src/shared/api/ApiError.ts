import type { Problem } from './types';

export type ApiErrorKind = 'http' | 'network' | 'timeout' | 'aborted';

/** Every failed API call ends in an ApiError; the UI never sees raw fetch errors. */
export class ApiError extends Error {
  readonly kind: ApiErrorKind;
  readonly status: number;
  readonly problem: Problem | null;

  constructor(kind: ApiErrorKind, status: number, problem: Problem | null, message: string) {
    super(message);
    this.name = 'ApiError';
    this.kind = kind;
    this.status = status;
    this.problem = problem;
  }

  get code(): string | undefined {
    return this.problem?.code;
  }

  get isUnauthorized(): boolean {
    return this.status === 401;
  }
}

/** Text for people: what happened and what to do (no stack traces, no HTTP jargon where avoidable). */
export function describeError(error: unknown): string {
  if (!(error instanceof ApiError)) {
    return 'Something went wrong. Reload the page and try again.';
  }
  switch (error.kind) {
    case 'network':
      return 'The server cannot be reached. Check that it is running and try again.';
    case 'timeout':
      return 'The server did not answer in time. Try again.';
    case 'aborted':
      return 'The request was cancelled.';
    case 'http':
      break;
  }
  switch (error.status) {
    case 400:
      return error.problem?.detail ?? 'The request is not valid.';
    case 401:
      return 'Your session has expired or the token is wrong. Sign in again.';
    case 403:
      return 'You do not have permission for this action.';
    case 404:
      return error.problem?.detail ?? 'The requested item does not exist.';
    case 429:
      return 'Too many requests. Wait a moment and try again.';
    default:
      return error.status >= 500
        ? `The server had a problem (error ${error.status}). Try again in a moment.`
        : (error.problem?.detail ?? `The request failed (error ${error.status}).`);
  }
}
