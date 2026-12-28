import { Component, input } from '@angular/core';

@Component({
  selector: 'cade-item-labels',
  template: `
    @if (labels().length) {
      <div class="acts">
        @for (label of labels(); track label) {
          <span class="chip">{{ label }}</span>
        }
      </div>
    }
  `,
  host: { class: 'contents' },
})
export class ItemLabels {
  readonly labels = input.required<string[]>();
}
