/**
 * The server sends a snapshot every second; a connection that has been silent this long is treated as lost even if
 * the browser did not report an error (half-open TCP connection, stalled proxy).
 */
export const STALL_MS = 5000;

/** First pause before the app opens a new stream itself, in milliseconds. */
export const FIRST_RETRY_MS = 1000;

/** Longest pause between attempts, so the dashboard comes back at most this long after the server does. */
export const MAX_RETRY_MS = 15_000;

/**
 * Pause before reconnection attempt number `attempt` (0, 1, 2, …): 1 s, 2 s, 4 s, 8 s, then 15 s, each with up to
 * 25 % random spread so that many open dashboards do not all reconnect at the same moment after a server restart.
 */
export function reconnectDelay(attempt: number, random: () => number = Math.random): number {
  const base = Math.min(MAX_RETRY_MS, FIRST_RETRY_MS * 2 ** Math.max(0, attempt));
  return Math.round(base * (0.75 + 0.25 * random()));
}
