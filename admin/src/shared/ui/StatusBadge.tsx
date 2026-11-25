import type { SessionStatus } from '@/shared/api/types';
import styles from './StatusBadge.module.css';

const LABELS: Record<SessionStatus, string> = {
  active: 'Active',
  completed: 'Completed',
  interrupted: 'Interrupted',
  failed: 'Failed',
};

/** Session status as text + colour (never colour alone). */
export function StatusBadge({ status }: { status: SessionStatus }) {
  return <span className={`${styles.badge} ${styles[status]}`}>{LABELS[status]}</span>;
}
