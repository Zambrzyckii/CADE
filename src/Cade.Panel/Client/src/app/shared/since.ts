import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';

import { clockWord } from './words';

const tickMs = 500;

@Component({
  selector: 'cade-since',
  template: '{{ before() }}{{ time() }}',
})
export class Since {
  readonly at = input.required<string>();
  readonly before = input('');

  private readonly now = signal(Date.now());

  protected readonly time = computed(() => clockWord(Math.max(0, (this.now() - Date.parse(this.at())) / 1000)));

  constructor() {
    const timer = window.setInterval(() => this.now.set(Date.now()), tickMs);
    inject(DestroyRef).onDestroy(() => window.clearInterval(timer));
  }
}
