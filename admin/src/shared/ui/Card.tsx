import type { HTMLAttributes, ReactNode } from 'react';
import styles from './Card.module.css';

/** `title` is the visible heading here, so the HTML `title` attribute (a string tooltip) is left out. */
export interface CardProps extends Omit<HTMLAttributes<HTMLElement>, 'title'> {
  title?: ReactNode;
  actions?: ReactNode;
}

/** Layout block with an optional heading row. */
export function Card({ title, actions, children, className, ...rest }: CardProps) {
  return (
    <section className={[styles.card, className].filter(Boolean).join(' ')} {...rest}>
      {(title || actions) && (
        <header className={styles.header}>
          {title && <h2 className={styles.title}>{title}</h2>}
          {actions && <div className={styles.actions}>{actions}</div>}
        </header>
      )}
      {children}
    </section>
  );
}
