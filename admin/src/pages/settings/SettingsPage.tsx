import { useState, type FormEvent } from 'react';
import { useSetAtom } from 'jotai';
import { api } from '@/app/services';
import { useAsync } from '@/shared/hooks/useAsync';
import { logger } from '@/shared/lib/logger';
import { pushToastAtom } from '@/shared/state/toasts';
import { Button, Card, ConfirmDialog, ErrorState, PageHeader, Skeleton } from '@/shared/ui';
import styles from './SettingsPage.module.css';

type Format = 'csv' | 'json';

/** W6 Monitoring & export (US-5.2, US-5.3): the monitoring switch for the E-0 baseline and the session export. */
export function SettingsPage() {
  const monitoring = useAsync((signal) => api.getMonitoring(signal), []);
  const toast = useSetAtom(pushToastAtom);
  const [saving, setSaving] = useState(false);
  const [confirmOff, setConfirmOff] = useState(false);
  const [format, setFormat] = useState<Format>('csv');
  const [exporting, setExporting] = useState(false);

  async function setEnabled(enabled: boolean) {
    setConfirmOff(false);
    setSaving(true);
    try {
      await api.setMonitoring(enabled);
      monitoring.reload();
      toast({
        kind: 'success',
        message: enabled ? 'Monitoring is on.' : 'Monitoring is off: downloads are not recorded.',
      });
    } catch {
      // the global error handler has shown the reason
    } finally {
      setSaving(false);
    }
  }

  async function onExport(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setExporting(true);
    try {
      const { blob, fileName } = await api.exportSessions(format);
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      link.click();
      URL.revokeObjectURL(url);
      toast({ kind: 'success', message: `Exported ${fileName}.` });
      logger.info('Sessions exported', { fileName, bytes: blob.size });
    } catch {
      // shown by the global error handler
    } finally {
      setExporting(false);
    }
  }

  const enabled = monitoring.data?.enabled;

  return (
    <>
      <PageHeader
        title="Monitoring & export"
        description="Settings for experiments: baseline runs and data export."
      />

      <div className={styles.grid}>
        <Card title="Session monitoring">
          {monitoring.error && !monitoring.data ? (
            <ErrorState error={monitoring.error} onRetry={monitoring.reload} />
          ) : enabled === undefined ? (
            <Skeleton lines={2} />
          ) : (
            <>
              <p className={styles.state} role="status">
                Monitoring is <strong>{enabled ? 'on' : 'off'}</strong>.{' '}
                {enabled
                  ? 'Every download is recorded as a session.'
                  : 'Downloads are delivered without recording (baseline E-0).'}
              </p>
              <Button
                variant={enabled ? 'danger' : 'primary'}
                loading={saving}
                onClick={() => (enabled ? setConfirmOff(true) : void setEnabled(true))}
              >
                {enabled ? 'Turn monitoring off' : 'Turn monitoring on'}
              </Button>
            </>
          )}
        </Card>

        <Card title="Export sessions">
          <form className={styles.form} onSubmit={onExport}>
            <fieldset className={styles.fieldset}>
              <legend>Format</legend>
              <label className={styles.radio}>
                <input
                  type="radio"
                  name="format"
                  value="csv"
                  checked={format === 'csv'}
                  onChange={() => setFormat('csv')}
                />
                CSV, for Excel or pandas
              </label>
              <label className={styles.radio}>
                <input
                  type="radio"
                  name="format"
                  value="json"
                  checked={format === 'json'}
                  onChange={() => setFormat('json')}
                />
                JSON, an array of Session objects
              </label>
            </fieldset>
            <Button type="submit" loading={exporting}>
              Download export
            </Button>
          </form>
        </Card>
      </div>

      <ConfirmDialog
        open={confirmOff}
        title="Turn monitoring off?"
        message="Downloads will not be recorded until you turn it on again. Use this only for baseline measurements (E-0)."
        confirmLabel="Turn off"
        danger
        onConfirm={() => void setEnabled(false)}
        onCancel={() => setConfirmOff(false)}
      />
    </>
  );
}
