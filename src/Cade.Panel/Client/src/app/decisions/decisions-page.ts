import { Component, computed } from '@angular/core';

import type { DecisionsResponse } from '../api/answers';
import { polled } from '../api/polled';
import { DecisionCard } from './decision-card';

@Component({
  selector: 'cade-decisions-page',
  imports: [DecisionCard],
  templateUrl: './decisions-page.html',
})
export class DecisionsPage {
  private readonly answer = polled<DecisionsResponse>('/api/decisions');

  protected readonly refresh = this.answer.refresh;
  protected readonly cards = computed(() => this.answer.value()?.cards);
}
