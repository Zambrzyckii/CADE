import { DestroyRef, Signal, computed, effect, inject, signal, untracked } from '@angular/core';

import { AnswerFailed, NotFound, readAnswer } from './panel-api';

export const pauseMs = 5000;

const failures = signal<ReadonlyMap<symbol, string | null>>(new Map());
export const pollFailed: Signal<boolean> = computed(() => failures().size > 0);
export const pollError: Signal<string | null> = computed(
  () => [...failures().values()].find(words => words !== null) ?? null,
);

export function polled<T>(
  path: string | (() => string | null),
): { value: Signal<T | undefined>; missing: Signal<boolean>; refresh: () => void } {
  if (typeof path !== 'string') {
    return following<T>(computed(path));
  }

  const poll = startPoll<T>(path);
  inject(DestroyRef).onDestroy(poll.end);
  return poll;
}

function following<T>(path: Signal<string | null>) {
  const started = signal<{ path: string; poll: ReturnType<typeof startPoll<T>> } | null>(null);

  effect(onCleanup => {
    const next = path();
    if (next === null) {
      started.set(null);
      return;
    }

    const poll = untracked(() => startPoll<T>(next));
    started.set({ path: next, poll });
    onCleanup(poll.end);
  });

  const current = computed(() => {
    const last = started();
    return last !== null && last.path === path() ? last.poll : null;
  });

  return {
    value: computed(() => current()?.value()),
    missing: computed(() => current()?.missing() ?? false),
    refresh: () => started()?.poll.refresh(),
  };
}

// The inner report takes undefined for a poll that does not fail, and null for one that fails without words.
function startPoll<T>(path: string) {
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

  const end = () => {
    document.removeEventListener('visibilitychange', onVisibility);
    window.clearTimeout(timer);
    stop.abort();
    report(undefined);
  };

  document.addEventListener('visibilitychange', onVisibility);
  void ask();

  return { value: value.asReadonly(), missing: missing.asReadonly(), refresh, end };
}
