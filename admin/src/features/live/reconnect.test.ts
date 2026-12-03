import { describe, expect, it } from 'vitest';
import { FIRST_RETRY_MS, MAX_RETRY_MS, reconnectDelay } from './reconnect';

describe('reconnectDelay', () => {
  it('doubles the pause after every failed attempt', () => {
    const delays = [0, 1, 2, 3].map((attempt) => reconnectDelay(attempt, () => 1));
    expect(delays).toEqual([1000, 2000, 4000, 8000]);
  });

  it('never waits longer than the maximum', () => {
    expect(reconnectDelay(10, () => 1)).toBe(MAX_RETRY_MS);
    expect(reconnectDelay(1000, () => 1)).toBe(MAX_RETRY_MS);
  });

  it('spreads the pause by up to a quarter so dashboards do not reconnect all at once', () => {
    expect(reconnectDelay(0, () => 0)).toBe(FIRST_RETRY_MS * 0.75);
    expect(reconnectDelay(0, () => 0.5)).toBe(FIRST_RETRY_MS * 0.875);
  });
});
