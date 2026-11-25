import '@testing-library/jest-dom/vitest';
import { afterEach } from 'vitest';
import { cleanup } from '@testing-library/react';

/**
 * Newer Node versions have their own global `localStorage`/`sessionStorage` (Web Storage API). Without the
 * `--localstorage-file` flag it is not usable, and it hides the jsdom implementation in tests. A small in-memory
 * Storage is installed instead, so the tests behave the same on every Node version.
 */
class MemoryStorage implements Storage {
  private items = new Map<string, string>();

  get length(): number {
    return this.items.size;
  }

  clear(): void {
    this.items.clear();
  }

  getItem(key: string): string | null {
    return this.items.get(key) ?? null;
  }

  key(index: number): string | null {
    return [...this.items.keys()][index] ?? null;
  }

  removeItem(key: string): void {
    this.items.delete(key);
  }

  setItem(key: string, value: string): void {
    this.items.set(key, String(value));
  }
}

function ensureStorage(name: 'localStorage' | 'sessionStorage'): void {
  let usable = false;
  try {
    const current = (globalThis as Record<string, unknown>)[name] as Storage | undefined;
    usable = typeof current?.getItem === 'function' && typeof current.clear === 'function';
  } catch {
    usable = false;
  }
  if (!usable) {
    Object.defineProperty(globalThis, name, {
      value: new MemoryStorage(),
      configurable: true,
      writable: true,
    });
  }
}

ensureStorage('localStorage');
ensureStorage('sessionStorage');

afterEach(() => {
  cleanup();
  sessionStorage.clear();
  localStorage.clear();
});
