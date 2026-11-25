import { useMemo, useState } from 'react';
import { api } from '@/app/services';
import { useAsync } from '@/shared/hooks/useAsync';
import { formatBytes, formatDateTime } from '@/shared/lib/format';
import type { FileItem } from '@/shared/api/types';
import {
  Card,
  DataTable,
  EmptyState,
  ErrorState,
  PageHeader,
  Select,
  Skeleton,
  TextField,
  type Column,
  type SelectOption,
} from '@/shared/ui';
import styles from './FilesPage.module.css';

type FileSort = 'name' | 'sizeBytes' | 'modifiedAt';
type FileColumn = FileSort | 'contentType' | 'actions';

const TYPE_OPTIONS: readonly SelectOption<string>[] = [
  { value: 'all', label: 'All types' },
  { value: 'video/', label: 'Video' },
  { value: 'audio/', label: 'Audio' },
  { value: 'image/', label: 'Images' },
  { value: 'application/', label: 'Documents & archives' },
];

/** W5 Files (US-1.1 from the administrator's side): catalog with search, type filter and sorting. */
export function FilesPage() {
  const files = useAsync((signal) => api.listFiles(signal), []);
  const [search, setSearch] = useState('');
  const [type, setType] = useState('all');
  const [sort, setSort] = useState<{ key: FileSort; direction: 'asc' | 'desc' }>({
    key: 'name',
    direction: 'asc',
  });

  const rows = useMemo(() => {
    const term = search.trim().toLowerCase();
    const list = (files.data ?? []).filter(
      (f) =>
        (type === 'all' || f.contentType.startsWith(type)) && (!term || f.name.toLowerCase().includes(term)),
    );
    const sign = sort.direction === 'asc' ? 1 : -1;
    return list.sort((a, b) => {
      const x = a[sort.key];
      const y = b[sort.key];
      return (
        sign * (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y)))
      );
    });
  }, [files.data, search, type, sort]);

  const columns: readonly Column<FileItem, FileColumn>[] = [
    {
      key: 'name',
      header: 'Name',
      render: (f) => <span className={styles.name}>{f.name}</span>,
      sortable: true,
    },
    { key: 'contentType', header: 'Type', render: (f) => f.contentType, hideOnMobile: true },
    {
      key: 'sizeBytes',
      header: 'Size',
      render: (f) => formatBytes(f.sizeBytes),
      sortable: true,
      align: 'right',
    },
    {
      key: 'modifiedAt',
      header: 'Modified',
      render: (f) => formatDateTime(f.modifiedAt),
      sortable: true,
      hideOnMobile: true,
    },
    {
      key: 'actions',
      header: 'Download',
      render: (f) => (
        <a href={api.fileContentUrl(f.name)} aria-label={`Download ${f.name}`}>
          Download
        </a>
      ),
    },
  ];

  return (
    <>
      <PageHeader title="Files" description="Files in the server storage folder (data/files)." />
      <Card>
        <div className={styles.toolbar}>
          <TextField
            label="Search"
            type="search"
            placeholder="File name"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Select label="Type" value={type} options={TYPE_OPTIONS} onChange={setType} />
        </div>
        {files.error && !files.data ? (
          <ErrorState error={files.error} onRetry={files.reload} />
        ) : !files.data ? (
          <Skeleton lines={6} label="Loading files…" />
        ) : rows.length === 0 ? (
          <EmptyState
            title={files.data.length === 0 ? 'The storage folder is empty.' : 'No files match the filter.'}
          >
            {files.data.length === 0 && 'Copy files into data/files on the server; they appear here at once.'}
          </EmptyState>
        ) : (
          <DataTable
            caption="Files"
            columns={columns}
            rows={rows}
            rowKey={(f) => f.name}
            sort={sort}
            onSortChange={(key) => {
              if (key === 'name' || key === 'sizeBytes' || key === 'modifiedAt') {
                setSort((s) => ({ key, direction: s.key === key && s.direction === 'asc' ? 'desc' : 'asc' }));
              }
            }}
          />
        )}
      </Card>
    </>
  );
}
