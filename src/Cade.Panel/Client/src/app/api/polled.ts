import { DestroyRef, Signal, computed, inject, signal } from '@angular/core';

import { AnswerFailed, NotFound, readAnswer } from './panel-api';

const pauseMs = 5000;

/**
 * Holds every failing poll with the words of the server or null.
 * It stands above every page, because the shell shows one notice for all of them.
 */
const failures = signal<ReadonlyMap<symbol, string | null>>(new Map());
export const pollFailed: Signal<boolean> = computed(() => failures().size > 0);
export const pollError: Signal<string | null> = computed(
  () => [...failures().values()].find(words => words !== null) ?? null,
);

/**
 * Asks at once and then every five seconds while the page is visible, and keeps the last good answer when a poll fails.
 * A 404 is no failed poll, because the panel gives it for a task or a run that it does not have, and it sets missing.
 * The inner report takes undefined for a poll that does not fail.
 */
export function polled<T>(path: string): { value: Signal<T | undefined>; missing: Signal<boolean> } {
  const destroyRef = inject(DestroyRef);
  const poll = Symbol(path);
  const value = signal<T | undefined>(undefined);
  const missing = signal(false);
  const stop = new AbortController();
  let timer: number | undefined;
  let asking = false;

  const report = (words: string | null | undefined) => {
    if (failures().get(poll) === words) {
      return;
    }

    failures.update(before => {
      const after = new Map(before);
      if (words === undefined) {
        after.delete(poll);
      } else {
        after.set(poll, words);
      }

      return after;
    });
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
      report(undefined);
    } catch (error) {
      if (!stop.signal.aborted) {
        if (error instanceof NotFound) {
          missing.set(true);
          report(undefined);
        } else {
          report(error instanceof AnswerFailed ? error.message : null);
        }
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
    report(undefined);
  });
  void ask();

  return { value: value.asReadonly(), missing: missing.asReadonly() };
}
