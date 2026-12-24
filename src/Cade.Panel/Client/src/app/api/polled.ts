import { DestroyRef, Signal, computed, inject, signal } from '@angular/core';

import { NotFound, readAnswer } from './panel-api';

const pauseMs = 5000;

// Counts over every page, because the shell shows one notice for all of them.
const failingPolls = signal(0);
export const pollFailed: Signal<boolean> = computed(() => failingPolls() > 0);

// Asks at once and then every five seconds while the page is visible. Keeps the last good answer when a poll fails.
// A 404 is no failed poll, because the panel gives it for a task or a run that it does not have. It sets `missing`.
export function polled<T>(path: string): { value: Signal<T | undefined>; failed: Signal<boolean>; missing: Signal<boolean> } {
  const destroyRef = inject(DestroyRef);
  const value = signal<T | undefined>(undefined);
  const failed = signal(false);
  const missing = signal(false);
  const stop = new AbortController();
  let timer: number | undefined;
  let asking = false;

  const setFailed = (next: boolean) => {
    if (failed() === next) {
      return;
    }

    failed.set(next);
    failingPolls.update(count => count + (next ? 1 : -1));
  };

  const ask = async () => {
    window.clearTimeout(timer);
    if (asking) {
      return;
    }

    asking = true;
    try {
      value.set(await readAnswer<T>(path, stop.signal));
      missing.set(false);
      setFailed(false);
    } catch (error) {
      if (!stop.signal.aborted) {
        const notFound = error instanceof NotFound;
        if (notFound) {
          missing.set(true);
        }

        setFailed(!notFound);
      }
    }

    asking = false;
    if (!stop.signal.aborted && !document.hidden) {
      timer = window.setTimeout(ask, pauseMs);
    }
  };

  const onVisibility = () => {
    if (document.hidden) {
      window.clearTimeout(timer);
    } else {
      void ask();
    }
  };

  document.addEventListener('visibilitychange', onVisibility);
  destroyRef.onDestroy(() => {
    document.removeEventListener('visibilitychange', onVisibility);
    window.clearTimeout(timer);
    stop.abort();
    setFailed(false);
  });
  void ask();

  return { value: value.asReadonly(), failed: failed.asReadonly(), missing: missing.asReadonly() };
}
