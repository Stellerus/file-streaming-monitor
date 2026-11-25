import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { AppLayout } from '@/layouts/AppLayout';
import { LoginPage } from '@/pages/login/LoginPage';
import { NotFoundPage } from '@/pages/not-found/NotFoundPage';
import { Skeleton } from '@/shared/ui';
import { RequireAuth } from './RequireAuth';

// Pages behind sign-in are loaded on demand (code splitting): the sign-in page does not download them.
const DashboardPage = lazy(() =>
  import('@/pages/dashboard/DashboardPage').then((m) => ({ default: m.DashboardPage })),
);
const SessionsPage = lazy(() =>
  import('@/pages/sessions/SessionsPage').then((m) => ({ default: m.SessionsPage })),
);
const SessionDetailsPage = lazy(() =>
  import('@/pages/session-details/SessionDetailsPage').then((m) => ({ default: m.SessionDetailsPage })),
);
const StatisticsPage = lazy(() =>
  import('@/pages/statistics/StatisticsPage').then((m) => ({ default: m.StatisticsPage })),
);
const FilesPage = lazy(() => import('@/pages/files/FilesPage').then((m) => ({ default: m.FilesPage })));
const SettingsPage = lazy(() =>
  import('@/pages/settings/SettingsPage').then((m) => ({ default: m.SettingsPage })),
);

/** Route table (navigation scheme W0–W8 of the UX specification). */
export function AppRoutes() {
  return (
    <Suspense fallback={<Skeleton lines={6} />}>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route
          element={
            <RequireAuth>
              <AppLayout />
            </RequireAuth>
          }
        >
          <Route index element={<Navigate to="/dashboard" replace />} />
          <Route path="dashboard" element={<DashboardPage />} />
          <Route path="sessions" element={<SessionsPage />} />
          <Route path="sessions/:id" element={<SessionDetailsPage />} />
          <Route path="statistics" element={<StatisticsPage />} />
          <Route path="files" element={<FilesPage />} />
          <Route path="settings" element={<SettingsPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Routes>
    </Suspense>
  );
}
