import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';

const tickMs = 500;

@Component({
  selector: 'cade-since',
  template: '{{ before() }}{{ time() }}',
})
export class Since {
  readonly at = input.required<string>();
  readonly before = input('');

  private readonly now = signal(Date.now());

  protected readonly time = computed(() => {
    const seconds = Math.max(0, (this.now() - Date.parse(this.at())) / 1000);
    return `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
  });

  constructor() {
    const timer = window.setInterval(() => this.now.set(Date.now()), tickMs);
    inject(DestroyRef).onDestroy(() => window.clearInterval(timer));
  }
}
