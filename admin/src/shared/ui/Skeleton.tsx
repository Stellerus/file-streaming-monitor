import styles from './Skeleton.module.css';

/** Placeholder blocks shown while data loads (announced once as "Loading…"). */
export function Skeleton({ lines = 3, label = 'Loading…' }: { lines?: number; label?: string }) {
  return (
    <div className={styles.wrap} role="status" aria-live="polite" data-testid="skeleton">
      <span className="visually-hidden">{label}</span>
      {Array.from({ length: lines }, (_, i) => (
        <div key={i} className={styles.line} aria-hidden="true" />
      ))}
    </div>
  );
}

export function SkeletonTiles({ count = 4 }: { count?: number }) {
  return (
    <div className={styles.tiles} role="status" data-testid="skeleton">
      <span className="visually-hidden">Loading…</span>
      {Array.from({ length: count }, (_, i) => (
        <div key={i} className={styles.tile} aria-hidden="true" />
      ))}
    </div>
  );
}
