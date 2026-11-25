import type { ReactNode } from 'react';
import styles from './AuthLayout.module.css';

/** Centered card for the sign-in page. */
export function AuthLayout({ children }: { children: ReactNode }) {
  return (
    <main className={styles.page}>
      <div className={styles.card}>{children}</div>
    </main>
  );
}
