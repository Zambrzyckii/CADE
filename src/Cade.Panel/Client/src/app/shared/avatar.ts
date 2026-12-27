import { Component, computed, input } from '@angular/core';

import type { Role } from '../api/answers';

@Component({
  selector: 'cade-avatar',
  template: '',
  host: { '[class]': 'classes()', 'aria-hidden': 'true' },
})
export class Avatar {
  // Not named role, because the attribute of that name means something to a screen reader.
  readonly who = input.required<Role | 'cade' | 'you'>();
  readonly mode = input('');

  protected readonly classes = computed(() => `avatar r-${this.who()} ${this.mode()}`);
}
