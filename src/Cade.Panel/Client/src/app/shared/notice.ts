import { Component, input } from '@angular/core';

@Component({
  selector: 'cade-notice',
  template: '<span class="pip"></span>{{ words() }}',
  host: { class: 'notice', role: 'status' },
})
export class Notice {
  readonly words = input.required<string>();
}
