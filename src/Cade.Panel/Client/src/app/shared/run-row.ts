import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { RunLine } from '../api/answers';
import { Avatar } from './avatar';
import { fromHere } from './back-link';
import { Since } from './since';
import { runTone } from './tones';
import { clockWord, moneyWord, resultReason, resultWord, runName } from './words';

// One run or the checks, in the list of an attempt or of a night.
@Component({
  selector: 'cade-run-row',
  imports: [Avatar, RouterLink, Since],
  template: `
    <cade-avatar [who]="run().role" [mode]="run().status === 'live' ? 'small live' : 'small'" />
    <span class="strong">{{ runName(run()) }}</span>
    <span class="outcome" [class]="tone()">
      {{ resultWord(run()) }}
      @if (why()) {
        <span class="label block">{{ why() }}</span>
      }
    </span>
    <span class="mono">
      @if (run().status === 'live') {
        <cade-since [at]="run().startedAt" />
      } @else {
        {{ time() }}
      }
    </span>
    @if (watching(); as watching) {
      <a class="btn small" [class]="watching.look" [routerLink]="['/runs', run().id]" [state]="fromHere()">
        {{ watching.words }}
      </a>
    } @else {
      <span class="mono">{{ cost() }}</span>
    }
  `,
  host: { class: 'run', '[class]': "'r-' + run().role", '[class.act]': 'watching()' },
})
export class RunRow {
  readonly run = input.required<RunLine>();

  protected readonly fromHere = fromHere;
  protected readonly resultWord = resultWord;
  protected readonly runName = runName;

  // The line colours only what went wrong and what waits for the owner.
  protected readonly tone = computed(() => {
    const tone = runTone(this.run());
    return tone === 'bad' || tone === 'wait' ? tone : 'soft';
  });

  protected readonly why = computed(() => (this.run().wentWrong ? resultReason(this.run()) : null));

  protected readonly time = computed(() => {
    const duration = this.run().durationMs;
    return duration === null ? '' : clockWord(duration / 1000);
  });

  protected readonly cost = computed(() => {
    const cost = this.run().costUsd;
    return cost === null ? '' : moneyWord(cost);
  });

  // The button that leads to the run while it works or after it was cut off. The checks have no page of their own.
  protected readonly watching = computed(() => {
    const { role, status } = this.run();
    if (role === 'checks' || status === 'ended') {
      return null;
    }

    return status === 'live'
      ? { words: 'Watch the agent', look: 'main' }
      : { words: 'See what it did', look: 'dark' };
  });
}
