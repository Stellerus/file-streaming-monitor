import { useEffect } from 'react';
import { useAtomValue, useSetAtom } from 'jotai';
import { dismissToastAtom, toastsAtom, type Toast } from '@/shared/state/toasts';
import styles from './ToastHost.module.css';

const LIFETIME_MS = 6000;

function ToastItem({ toast }: { toast: Toast }) {
  const dismiss = useSetAtom(dismissToastAtom);
  useEffect(() => {
    const id = setTimeout(() => dismiss(toast.id), LIFETIME_MS);
    return () => clearTimeout(id);
  }, [toast.id, dismiss]);

  return (
    <div
      className={`${styles.toast} ${styles[toast.kind]}`}
      role={toast.kind === 'error' ? 'alert' : 'status'}
    >
      <span>{toast.message}</span>
      <button
        type="button"
        className={styles.close}
        onClick={() => dismiss(toast.id)}
        aria-label="Dismiss notification"
      >
        ×
      </button>
    </div>
  );
}

/** Global notifications (errors from the API interceptor, results of actions). */
export function ToastHost() {
  const toasts = useAtomValue(toastsAtom);
  return (
    <div className={styles.host} aria-live="polite" data-testid="toasts">
      {toasts.map((toast) => (
        <ToastItem key={toast.id} toast={toast} />
      ))}
    </div>
  );
}
