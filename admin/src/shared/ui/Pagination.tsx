import { Button } from './Button';
import styles from './Pagination.module.css';

export interface PaginationProps {
  page: number;
  pageCount: number;
  onPageChange: (page: number) => void;
  summary: string;
}

export function Pagination({ page, pageCount, onPageChange, summary }: PaginationProps) {
  return (
    <nav className={styles.pagination} aria-label="Pagination">
      <span className={styles.summary}>{summary}</span>
      <div className={styles.buttons}>
        <Button variant="secondary" size="s" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>
          Previous
        </Button>
        <span aria-current="page">
          Page {page} of {pageCount}
        </span>
        <Button
          variant="secondary"
          size="s"
          disabled={page >= pageCount}
          onClick={() => onPageChange(page + 1)}
        >
          Next
        </Button>
      </div>
    </nav>
  );
}
