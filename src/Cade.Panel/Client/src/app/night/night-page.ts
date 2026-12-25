import { Component, computed, signal } from '@angular/core';

import type { Night, NightsResponse } from '../api/answers';
import { polled } from '../api/polled';
import { Avatar } from '../shared/avatar';
import { countWord, moneyWord, nightWord } from '../shared/words';
import { NightView, dayWord } from './night-view';

@Component({
  selector: 'cade-night-page',
  imports: [Avatar, NightView],
  templateUrl: './night-page.html',
})
export class NightPage {
  private readonly answer = polled<NightsResponse>('/api/nights').value;

  /** The job whose row is open. A job that left the answer has no row, so nothing shows as open then. */
  protected readonly opened = signal<number | null>(null);

  protected readonly page = computed(() => {
    const answer = this.answer();
    if (!answer) {
      return null;
    }

    const [newest, ...others] = answer.nights;
    return { newest, others: others.map(rowOf) };
  });

  protected toggle(job: number): void {
    this.opened.update(opened => (opened === job ? null : job));
  }
}

function rowOf(night: Night) {
  const { job, repository, runsStarted, costUsd, findings } = night.line;
  const cost = costUsd === null ? 'open' : moneyWord(costUsd);
  return {
    job,
    night,
    title: `${dayWord(night.line.night)}, ${repository}`,
    words: nightWord(night.line),
    result: `${countWord(runsStarted, 'agent run')}, ${cost}, ${countWord(findings, 'finding')}`,
  };
}
