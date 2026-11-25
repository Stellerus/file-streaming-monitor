import type { ReactNode } from 'react';
import { describeError } from '@/shared/api/ApiError';
import { Button } from './Button';
import styles from './StateViews.module.css';

/** Error in place of the content: what happened and a retry button. */
export function ErrorState({
  error,
  onRetry,
  title = 'Could not load the data',
}: {
  error: unknown;
  onRetry?: () => void;
  title?: string;
}) {
  return (
    <div className={`${styles.box} ${styles.error}`} role="alert" data-testid="error-state">
      <strong>{title}</strong>
      <p>{describeError(error)}</p>
      {onRetry && (
        <Button variant="secondary" size="s" onClick={onRetry}>
          Try again
        </Button>
      )}
    </div>
  );
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className={styles.box} data-testid="empty-state">
      <strong>{title}</strong>
      {children && <div>{children}</div>}
    </div>
  );
}
