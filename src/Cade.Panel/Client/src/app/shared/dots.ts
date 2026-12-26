import { Component, computed, input } from '@angular/core';

import { stepWords } from './words';

@Component({
  selector: 'cade-dots',
  template: `
    @for (label of labels; track label) {
      @if (track()) {
        <div [class]="marks()[$index]"><i></i>{{ label }}</div>
      } @else {
        <i [class]="marks()[$index]"></i>
      }
    }
  `,
  host: { '[class]': "track() ? 'track6' : 'dots6'" },
})
export class Dots {
  readonly step = input.required<number>();
  readonly current = input<'at' | 'halt' | 'done'>('at');
  readonly track = input(false);

  protected readonly labels = stepWords;

  protected readonly marks = computed(() =>
    stepWords.map((_, place) => {
      if (place < this.step()) {
        return 'done';
      }

      return place === this.step() ? this.current() : '';
    }),
  );
}
