import { describe, expect, it } from 'vitest';
import { hasErrors, validatePeriod, validateToken } from './validation';

describe('validateToken', () => {
  it('requires a value', () => {
    expect(validateToken('   ')).toBe('Enter the administrator token.');
  });

  it('rejects spaces and short or long values', () => {
    expect(validateToken('abc def12')).toBe('The token cannot contain spaces.');
    expect(validateToken('short')).toBe('The token is too short (at least 8 characters).');
    expect(validateToken('x'.repeat(257))).toBe('The token is too long (at most 256 characters).');
  });

  it('accepts a generated token', () => {
    expect(validateToken('3f9c0a1b2c3d4e5f6a7b8c9d0e1f2a3b')).toBeNull();
  });
});

describe('validatePeriod', () => {
  const now = new Date('2026-11-24T12:00:00');

  it('allows an empty period (all time)', () => {
    expect(hasErrors(validatePeriod('', '', now))).toBe(false);
  });

  it('requires the start before the end', () => {
    expect(validatePeriod('2026-11-24T10:00', '2026-11-24T09:00', now)).toEqual({
      to: 'The end must be later than the start.',
    });
  });

  it('rejects a start in the future', () => {
    expect(validatePeriod('2026-11-25T10:00', '', now)).toEqual({
      from: 'The start cannot be in the future.',
    });
  });
});
