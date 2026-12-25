import { Component, DestroyRef, afterNextRender, computed, inject, input, signal } from '@angular/core';

import { moneyWord } from '../shared/words';

const countMs = 900;

/** Counts up from 0 when it appears. A later value shows at once. */
@Component({
  selector: 'cade-count',
  template: '{{ words() }}',
})
export class Count {
  readonly value = input.required<number>();
  readonly money = input(false);

  /**
   * How far the count has got, from 0 to 1.
   * It starts at 1 when the class named still on the root element says that the visitor asked for less motion.
   */
  private readonly share = signal(document.documentElement.classList.contains('still') ? 1 : 0);

  protected readonly words = computed(() => {
    const value = this.value() * this.share();
    return this.money() ? moneyWord(value) : String(Math.round(value));
  });

  constructor() {
    let frame = 0;
    afterNextRender(() => {
      const start = performance.now();
      const step = (time: number) => {
        const passed = Math.min(1, Math.max(0, time - start) / countMs);
        this.share.set(1 - (1 - passed) ** 3);
        if (passed < 1) {
          frame = requestAnimationFrame(step);
        }
      };
      if (this.share() < 1) {
        frame = requestAnimationFrame(step);
      }
    });
    inject(DestroyRef).onDestroy(() => cancelAnimationFrame(frame));
  }
}
