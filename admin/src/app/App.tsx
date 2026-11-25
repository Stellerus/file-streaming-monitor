import { useEffect } from 'react';
import { BrowserRouter } from 'react-router-dom';
import { Provider } from 'jotai';
import { appStore } from '@/shared/state/store';
import { themeAtom } from '@/shared/state/theme';
import { ToastHost } from '@/shared/ui';
import { ErrorBoundary } from './ErrorBoundary';
import { AppRoutes } from './routes';

export function App() {
  useEffect(() => {
    document.documentElement.dataset.theme = appStore.get(themeAtom);
  }, []);

  return (
    <ErrorBoundary>
      <Provider store={appStore}>
        <BrowserRouter>
          <AppRoutes />
        </BrowserRouter>
        <ToastHost />
      </Provider>
    </ErrorBoundary>
  );
}
