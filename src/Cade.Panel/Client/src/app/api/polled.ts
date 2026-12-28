import { DestroyRef, Signal, computed, inject, signal } from '@angular/core';

import { AnswerFailed, NotFound, readAnswer } from './panel-api';

export const pauseMs = 5000;

const failures = signal<ReadonlyMap<symbol, string | null>>(new Map());
export const pollFailed: Signal<boolean> = computed(() => failures().size > 0);
export const pollError: Signal<string | null> = computed(
  () => [...failures().values()].find(words => words !== null) ?? null,
);

// The inner report takes undefined for a poll that does not fail, and null for one that fails without words.
export function polled<T>(path: string): { value: Signal<T | undefined>; missing: Signal<boolean>; refresh: () => void } {
  const destroyRef = inject(DestroyRef);
  const poll = Symbol(path);
  const value = signal<T | undefined>(undefined);
  const missing = signal(false);
  const stop = new AbortController();
  let timer: number | undefined;
  let asking = false;
  let askAgain = false;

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
      const answer = await readAnswer<T>(path, stop.signal);
      if (!askAgain) {
        value.set(answer);
      }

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
    if (stop.signal.aborted) {
      return;
    }

    if (askAgain) {
      askAgain = false;
      void ask();
    } else if (!document.hidden) {
      timer = window.setTimeout(ask, pauseMs);
    }
  };

  const refresh = () => {
    askAgain = asking;
    void ask();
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

  return { value: value.asReadonly(), missing: missing.asReadonly(), refresh };
}
