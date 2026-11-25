import { describe, expect, it, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { Provider, createStore } from 'jotai';
import { ApiError } from '@/shared/api/ApiError';
import { LoginPage } from './LoginPage';

/*
 * A plain stub instead of vi.fn: newer Vitest versions observe the promise a vi.fn returns, and a rejected
 * promise is then reported as a test failure even though the page handles it. The stub records the calls itself.
 */
const server = vi.hoisted(() => ({
  calls: [] as string[],
  answer: (async () => undefined) as (token: string) => Promise<void>,
}));

vi.mock('@/app/services', () => ({
  api: {
    verifyToken: (token: string) => {
      server.calls.push(token);
      return server.answer(token);
    },
  },
}));

function renderLogin() {
  return render(
    <Provider store={createStore()}>
      <MemoryRouter initialEntries={['/login']}>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/dashboard" element={<p>Dashboard page</p>} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

describe('LoginPage', () => {
  beforeEach(() => {
    server.calls = [];
    server.answer = async () => undefined;
  });

  it('validates the token before calling the server', async () => {
    const user = userEvent.setup();
    renderLogin();

    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(screen.getByText('Enter the administrator token.')).toBeInTheDocument();
    expect(screen.getByLabelText('Administrator token')).toHaveAttribute('aria-invalid', 'true');

    await user.type(screen.getByLabelText('Administrator token'), 'abc');
    expect(screen.getByText('The token is too short (at least 8 characters).')).toBeInTheDocument();
    expect(server.calls).toEqual([]);
  });

  it('shows the server answer for a wrong token and keeps the form', async () => {
    server.answer = async () => {
      throw new ApiError('http', 401, { code: 'unauthorized' }, 'Unauthorized');
    };
    const user = userEvent.setup();
    renderLogin();

    await user.type(screen.getByLabelText('Administrator token'), 'wrong-token-123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByText(/This token is not valid for this server/)).toBeInTheDocument();
    expect(screen.getByLabelText('Administrator token')).toHaveValue('wrong-token-123');
  });

  it('stores a valid token in sessionStorage and opens the dashboard', async () => {
    const user = userEvent.setup();
    renderLogin();

    await user.type(screen.getByLabelText('Administrator token'), 'test-admin-token-123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByText('Dashboard page')).toBeInTheDocument();
    expect(server.calls).toEqual(['test-admin-token-123']);
    expect(sessionStorage.getItem('fsm.adminToken')).toBe('test-admin-token-123');
    expect(localStorage.getItem('fsm.adminToken')).toBeNull();
  });
});
