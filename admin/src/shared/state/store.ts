import { createStore } from 'jotai';

/**
 * The single Jotai store of the app. React components use it through <Provider store={appStore}>; non-React code
 * (the HTTP error listener, the live stream) reads and writes it directly.
 */
export const appStore = createStore();
