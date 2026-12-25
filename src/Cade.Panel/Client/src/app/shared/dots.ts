import { Component, computed, input } from '@angular/core';

import { stepWords } from './words';

// The six steps of a task, as dots in a table or as a track with the name under each step. The caller sets the colour.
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
  // From 0 to 5, and 6 once the task left the line.
  readonly step = input.required<number>();
  // The mark of the step itself. A track also shows a step that halted, or one at which nothing works any more.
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
