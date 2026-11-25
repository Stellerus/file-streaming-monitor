import { describe, expect, it } from 'vitest';
import { formatBytes, formatDuration, formatPercent, formatSpeed, progressFraction } from './format';

describe('format', () => {
  it('formats sizes with binary units', () => {
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(1536)).toBe('1.5 KB');
    expect(formatBytes(52_428_800)).toBe('50 MB');
    expect(formatBytes(2_147_483_648)).toBe('2.0 GB');
  });

  it('formats speeds and durations', () => {
    expect(formatSpeed(2_097_152)).toBe('2.0 MB/s');
    expect(formatSpeed(null)).toBe('—');
    expect(formatDuration(45_000)).toBe('45 s');
    expect(formatDuration(185_000)).toBe('3 min 05 s');
    expect(formatDuration(3_720_000)).toBe('1 h 02 min');
  });

  it('keeps progress between 0 and 1', () => {
    expect(progressFraction(50, 100)).toBe(0.5);
    expect(progressFraction(150, 100)).toBe(1);
    expect(progressFraction(10, 0)).toBe(0);
    expect(formatPercent(0.1071)).toBe('11 %');
    expect(formatPercent(0.05)).toBe('5.0 %');
  });
});
