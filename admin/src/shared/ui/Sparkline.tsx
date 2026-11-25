import styles from './Sparkline.module.css';

export interface SparklinePoint {
  time: number;
  value: number;
}

/**
 * Small area chart of the last minute of total throughput (inline SVG, no chart library).
 * The numbers are also given as text for screen readers.
 */
export function Sparkline({
  points,
  label,
  format,
}: {
  points: readonly SparklinePoint[];
  label: string;
  format: (v: number) => string;
}) {
  const width = 600;
  const height = 120;
  const peak = Math.max(0, ...points.map((p) => p.value));
  // Scale for drawing only: at least 1, so an idle line (all zeros) stays at the bottom instead of dividing by 0.
  const max = Math.max(1, peak);
  const step = points.length > 1 ? width / (points.length - 1) : width;
  const coords = points.map(
    (p, i) => `${(i * step).toFixed(1)},${(height - (p.value / max) * (height - 8)).toFixed(1)}`,
  );
  const last = points.at(-1)?.value ?? 0;

  return (
    <figure className={styles.figure}>
      <svg
        viewBox={`0 0 ${width} ${height}`}
        preserveAspectRatio="none"
        className={styles.svg}
        role="img"
        aria-label={`${label}: now ${format(last)}, peak ${format(peak)}`}
      >
        <line x1="0" y1={height - 0.5} x2={width} y2={height - 0.5} className={styles.axis} />
        {coords.length > 1 && (
          <>
            <polygon points={`0,${height} ${coords.join(' ')} ${width},${height}`} className={styles.area} />
            <polyline points={coords.join(' ')} className={styles.line} />
          </>
        )}
      </svg>
      <figcaption className={styles.caption}>
        <span>{label}</span>
        <span>
          now <strong>{format(last)}</strong> · peak {format(peak)}
        </span>
      </figcaption>
    </figure>
  );
}
