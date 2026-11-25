import { useState, type FormEvent } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { useAtom, useAtomValue, useSetAtom } from 'jotai';
import { api } from '@/app/services';
import { AuthLayout } from '@/layouts/AuthLayout';
import { ApiError, describeError } from '@/shared/api/ApiError';
import { validateToken } from '@/shared/lib/validation';
import { authAtom, isSignedInAtom, signOutReasonAtom } from '@/shared/state/auth';
import { Button, Checkbox, TextField } from '@/shared/ui';
import styles from './LoginPage.module.css';

/**
 * W0 Sign in. Controlled form: the token is validated on submit and then while typing; a valid-looking token is
 * checked against the server (GET /api/admin/monitoring) before it is stored.
 */
export function LoginPage() {
  const signedIn = useAtomValue(isSignedInAtom);
  const setAuth = useSetAtom(authAtom);
  const [reason, setReason] = useAtom(signOutReasonAtom);
  const navigate = useNavigate();
  const location = useLocation();
  const from = (location.state as { from?: string } | null)?.from ?? '/dashboard';

  const [token, setToken] = useState('');
  const [remember, setRemember] = useState(false);
  const [submitted, setSubmitted] = useState(false);
  const [checking, setChecking] = useState(false);
  const [serverError, setServerError] = useState<string | null>(null);

  const fieldError = submitted ? validateToken(token) : null;

  if (signedIn) return <Navigate to={from} replace />;

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSubmitted(true);
    setServerError(null);
    if (validateToken(token)) return;

    setChecking(true);
    try {
      await api.verifyToken(token.trim());
      setReason(null);
      setAuth({ token: token.trim(), remember });
      navigate(from, { replace: true });
    } catch (error) {
      setServerError(
        error instanceof ApiError && error.status === 401
          ? 'This token is not valid for this server. Check ADMIN_TOKEN in the server .env file or the server log.'
          : describeError(error),
      );
    } finally {
      setChecking(false);
    }
  }

  return (
    <AuthLayout>
      <h1 className={styles.title}>Sign in</h1>
      <p className={styles.lead}>Administration of the File Streaming Monitor server.</p>

      {reason && (
        <p className={styles.notice} role="status">
          {reason}
        </p>
      )}

      <form
        className={styles.form}
        onSubmit={onSubmit}
        noValidate
        aria-describedby={serverError ? 'login-error' : undefined}
      >
        <TextField
          label="Administrator token"
          name="token"
          type="password"
          autoComplete="current-password"
          value={token}
          onChange={(event) => setToken(event.target.value)}
          error={fieldError}
          hint="The value of ADMIN_TOKEN on the server. If it is not set, the server prints a temporary token in its log."
          disabled={checking}
          autoFocus
        />
        <Checkbox
          checked={remember}
          onChange={(event) => setRemember(event.target.checked)}
          disabled={checking}
          label={
            <>
              Remember on this device
              <span className={styles.warning}>
                Only on a personal computer: the token stays in this browser until you sign out.
              </span>
            </>
          }
        />
        {serverError && (
          <p id="login-error" className={styles.serverError} role="alert">
            {serverError}
          </p>
        )}
        <Button type="submit" loading={checking}>
          {checking ? 'Checking…' : 'Sign in'}
        </Button>
      </form>
    </AuthLayout>
  );
}
