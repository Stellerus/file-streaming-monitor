import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { DataTable, type Column } from './DataTable';

interface Row {
  name: string;
  size: number;
}

const rows: Row[] = [
  { name: 'b.mp4', size: 20 },
  { name: 'a.pdf', size: 30 },
  { name: 'c.zip', size: 10 },
];

const columns: readonly Column<Row, 'name' | 'size'>[] = [
  { key: 'name', header: 'Name', render: (r) => r.name, sortable: true },
  { key: 'size', header: 'Size', render: (r) => String(r.size), sortable: true },
];

function SortableTable({ onRowClick }: { onRowClick?: (row: Row) => void }) {
  const [sort, setSort] = useState<{ key: 'name' | 'size'; direction: 'asc' | 'desc' }>({
    key: 'name',
    direction: 'asc',
  });
  const sorted = [...rows].sort(
    (a, b) => (sort.direction === 'asc' ? 1 : -1) * (a[sort.key] > b[sort.key] ? 1 : -1),
  );
  return (
    <DataTable
      caption="Files"
      columns={columns}
      rows={sorted}
      rowKey={(r) => r.name}
      sort={sort}
      onSortChange={(key) =>
        setSort((s) => ({ key, direction: s.key === key && s.direction === 'asc' ? 'desc' : 'asc' }))
      }
      onRowClick={onRowClick}
      rowLabel={(r) => `Open ${r.name}`}
    />
  );
}

const firstCells = () =>
  screen
    .getAllByRole('row')
    .slice(1)
    .map((row) => within(row).getAllByRole('cell')[0]?.textContent);

describe('DataTable', () => {
  it('sorts by a column header and exposes aria-sort', async () => {
    const user = userEvent.setup();
    render(<SortableTable />);
    expect(firstCells()).toEqual(['a.pdf', 'b.mp4', 'c.zip']);

    await user.click(screen.getByRole('button', { name: /Size/ }));

    expect(firstCells()).toEqual(['c.zip', 'b.mp4', 'a.pdf']);
    expect(screen.getByRole('columnheader', { name: /Size/ })).toHaveAttribute('aria-sort', 'ascending');

    await user.click(screen.getByRole('button', { name: /Size/ }));
    expect(screen.getByRole('columnheader', { name: /Size/ })).toHaveAttribute('aria-sort', 'descending');
  });

  it('opens a row with the mouse and with Enter', async () => {
    const user = userEvent.setup();
    const onRowClick = vi.fn();
    render(<SortableTable onRowClick={onRowClick} />);

    await user.click(screen.getByRole('row', { name: 'Open a.pdf' }));
    screen.getByRole('row', { name: 'Open c.zip' }).focus();
    await user.keyboard('{Enter}');

    expect(onRowClick.mock.calls.map(([row]) => (row as Row).name)).toEqual(['a.pdf', 'c.zip']);
  });
});
