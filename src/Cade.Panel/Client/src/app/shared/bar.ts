import { Component, computed, input } from '@angular/core';

const places = 6;

@Component({
  selector: 'cade-bar',
  template: `
    @for (mark of marks(); track $index) {
      <i [class]="mark"></i>
    }
  `,
  host: { class: 'bar6', 'aria-hidden': 'true' },
})
export class Bar {
  readonly step = input.required<number>();
  readonly halted = input(false);

  protected readonly marks = computed(() =>
    Array.from({ length: places }, (_, place) => {
      if (place < this.step()) {
        return 'done';
      }

      return place > this.step() ? '' : this.halted() ? 'halt' : 'at';
    }),
  );
}
