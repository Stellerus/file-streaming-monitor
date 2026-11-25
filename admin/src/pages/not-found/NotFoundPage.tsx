import { Link } from 'react-router-dom';
import { EmptyState, PageHeader } from '@/shared/ui';

export function NotFoundPage() {
  return (
    <>
      <PageHeader title="Page not found" />
      <EmptyState title="There is no page at this address.">
        <Link to="/dashboard">Go to the dashboard</Link>
      </EmptyState>
    </>
  );
}
