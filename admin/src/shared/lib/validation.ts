/** Form rules. Each function returns an error message, or null when the value is valid. */

export function validateToken(value: string): string | null {
  const token = value.trim();
  if (token.length === 0) return 'Enter the administrator token.';
  if (/\s/.test(token)) return 'The token cannot contain spaces.';
  if (token.length < 8) return 'The token is too short (at least 8 characters).';
  if (token.length > 256) return 'The token is too long (at most 256 characters).';
  return null;
}

export interface PeriodErrors {
  from?: string;
  to?: string;
}

/** Statistics period: both optional; each must be a valid date; from must be before to; not in the future. */
export function validatePeriod(from: string, to: string, now: Date = new Date()): PeriodErrors {
  const errors: PeriodErrors = {};
  const fromDate = from ? new Date(from) : null;
  const toDate = to ? new Date(to) : null;

  if (fromDate && Number.isNaN(fromDate.getTime())) errors.from = 'Enter a valid date and time.';
  if (toDate && Number.isNaN(toDate.getTime())) errors.to = 'Enter a valid date and time.';
  if (!errors.from && fromDate && fromDate.getTime() > now.getTime())
    errors.from = 'The start cannot be in the future.';
  if (!errors.from && !errors.to && fromDate && toDate && fromDate.getTime() >= toDate.getTime()) {
    errors.to = 'The end must be later than the start.';
  }
  return errors;
}

export function hasErrors(errors: object): boolean {
  return Object.values(errors).some(Boolean);
}
