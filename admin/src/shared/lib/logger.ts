/* Basic logging: structured console output plus an in-memory ring buffer that can be inspected in the
   browser console with `window.__fsmLog` when reproducing a problem. */

export type LogLevel = 'info' | 'warn' | 'error';

export interface LogEntry {
  time: string;
  level: LogLevel;
  message: string;
  context?: unknown;
}

const MAX_ENTRIES = 100;
const entries: LogEntry[] = [];

function write(level: LogLevel, message: string, context?: unknown): void {
  const entry: LogEntry = { time: new Date().toISOString(), level, message, context };
  entries.push(entry);
  if (entries.length > MAX_ENTRIES) entries.shift();
  const line = `[fsm] ${entry.time} ${level.toUpperCase()} ${message}`;
  const args: unknown[] = context === undefined ? [line] : [line, context];
  // Explicit calls (not console[level]) so the no-console rule can see that only info, warn and error are used.
  switch (level) {
    case 'info':
      console.info(...args);
      break;
    case 'warn':
      console.warn(...args);
      break;
    case 'error':
      console.error(...args);
      break;
  }
}

export const logger = {
  info: (message: string, context?: unknown) => write('info', message, context),
  warn: (message: string, context?: unknown) => write('warn', message, context),
  error: (message: string, context?: unknown) => write('error', message, context),
  entries: (): readonly LogEntry[] => entries,
};

if (typeof window !== 'undefined') {
  (window as unknown as { __fsmLog: typeof logger }).__fsmLog = logger;
}
