import { atom } from 'jotai';

export type ToastKind = 'success' | 'info' | 'warning' | 'error';

export interface Toast {
  id: number;
  kind: ToastKind;
  message: string;
}

export const toastsAtom = atom<Toast[]>([]);

let nextId = 1;

/** Adds a toast unless the same message is already shown (avoids a stack of identical errors). */
export const pushToastAtom = atom(null, (get, set, toast: Omit<Toast, 'id'>) => {
  if (get(toastsAtom).some((t) => t.message === toast.message)) return;
  set(toastsAtom, [...get(toastsAtom), { ...toast, id: nextId++ }].slice(-4));
});

export const dismissToastAtom = atom(null, (get, set, id: number) => {
  set(
    toastsAtom,
    get(toastsAtom).filter((t) => t.id !== id),
  );
});
