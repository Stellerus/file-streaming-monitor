import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from '@/app/App';
import { logger } from '@/shared/lib/logger';
import '@/styles/global.css';

// Errors outside React rendering (event handlers, promises) are logged as well.
window.addEventListener('error', (event) => logger.error('Uncaught error', event.error ?? event.message));
window.addEventListener('unhandledrejection', (event) =>
  logger.error('Unhandled promise rejection', event.reason),
);

const root = document.getElementById('root');
if (!root) throw new Error('Root element #root not found');

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
