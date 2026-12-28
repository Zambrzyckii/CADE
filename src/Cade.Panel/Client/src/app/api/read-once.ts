import { Signal, computed, effect, signal } from '@angular/core';

import { NotFound, readAnswer } from './panel-api';
import { pauseMs } from './polled';

interface Read<T> { path: string; answer?: T }

export function readOnce<T>(path: () => string | null): { value: Signal<T | undefined>; missing: Signal<boolean> } {
  const asked = computed(path);
  const read = signal<Read<T> | undefined>(undefined);
  const current = computed(() => (read()?.path === asked() ? read() : undefined));

  effect(onCleanup => {
    const address = asked();
    read.set(undefined);
    if (address === null) {
      return;
    }

    const replaced = new AbortController();
    let timer: number | undefined;

    const ask = async () => {
      try {
        const answer = await readAnswer<T>(address, replaced.signal);
        if (!replaced.signal.aborted) {
          read.set({ path: address, answer });
        }
      } catch (error) {
        if (replaced.signal.aborted) {
          return;
        }

        if (error instanceof NotFound) {
          read.set({ path: address });
        } else {
          timer = window.setTimeout(ask, pauseMs);
        }
      }
    };

    onCleanup(() => {
      window.clearTimeout(timer);
      replaced.abort();
    });
    void ask();
  });

  const value = computed(() => current()?.answer);
  const missing = computed(() => {
    const found = current();
    return found !== undefined && found.answer === undefined;
  });
  return { value, missing };
}
