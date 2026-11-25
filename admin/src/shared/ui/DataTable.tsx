import type { ReactNode } from 'react';
import styles from './DataTable.module.css';

export interface Column<T, K extends string> {
  key: K;
  header: string;
  render: (row: T) => ReactNode;
  sortable?: boolean;
  align?: 'left' | 'right';
  /** Hidden on narrow screens (mobile). */
  hideOnMobile?: boolean;
}

export interface DataTableProps<T, K extends string> {
  caption: string;
  columns: readonly Column<T, K>[];
  rows: readonly T[];
  rowKey: (row: T) => string;
  sort?: { key: K; direction: 'asc' | 'desc' };
  onSortChange?: (key: K) => void;
  onRowClick?: (row: T) => void;
  rowLabel?: (row: T) => string;
}

/**
 * Generic table: sortable column headers (buttons with aria-sort), optional clickable rows that also work with
 * the keyboard (Enter), and columns that collapse on mobile.
 */
export function DataTable<T, K extends string>({
  caption,
  columns,
  rows,
  rowKey,
  sort,
  onSortChange,
  onRowClick,
  rowLabel,
}: DataTableProps<T, K>) {
  return (
    <div className={styles.scroll}>
      <table className={styles.table}>
        <caption className="visually-hidden">{caption}</caption>
        <thead>
          <tr>
            {columns.map((column) => {
              const active = sort?.key === column.key;
              const ariaSort = active ? (sort?.direction === 'asc' ? 'ascending' : 'descending') : undefined;
              return (
                <th
                  key={column.key}
                  scope="col"
                  aria-sort={ariaSort}
                  className={[
                    column.align === 'right' ? styles.right : '',
                    column.hideOnMobile ? styles.optional : '',
                  ]
                    .filter(Boolean)
                    .join(' ')}
                >
                  {column.sortable && onSortChange ? (
                    <button
                      type="button"
                      className={styles.sortButton}
                      onClick={() => onSortChange(column.key)}
                    >
                      {column.header}
                      <span aria-hidden="true" className={styles.arrow}>
                        {active ? (sort?.direction === 'asc' ? '▲' : '▼') : '↕'}
                      </span>
                    </button>
                  ) : (
                    column.header
                  )}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr
              key={rowKey(row)}
              className={onRowClick ? styles.clickable : undefined}
              tabIndex={onRowClick ? 0 : undefined}
              aria-label={onRowClick && rowLabel ? rowLabel(row) : undefined}
              onClick={onRowClick ? () => onRowClick(row) : undefined}
              onKeyDown={
                onRowClick
                  ? (event) => {
                      if (event.key === 'Enter') onRowClick(row);
                    }
                  : undefined
              }
            >
              {columns.map((column) => (
                <td
                  key={column.key}
                  className={[
                    column.align === 'right' ? styles.right : '',
                    column.hideOnMobile ? styles.optional : '',
                  ]
                    .filter(Boolean)
                    .join(' ')}
                >
                  {column.render(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
