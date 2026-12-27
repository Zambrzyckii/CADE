import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { RunLine, TaskLine } from '../api/answers';
import { Avatar } from './avatar';
import { fromHere } from './back-link';
import { stoppedByOwner } from './owner-stop';
import { Since } from './since';
import { runTone } from './tones';
import { clockWord, moneyWord, resultReason, resultWord, runName } from './words';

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
  readonly task = input<TaskLine | null>(null);

  protected readonly fromHere = fromHere;
  protected readonly resultWord = resultWord;
  protected readonly runName = runName;

  protected readonly tone = computed(() => {
    const tone = runTone(this.run());
    return tone === 'bad' || tone === 'wait' ? tone : 'soft';
  });

  protected readonly why = computed(() => {
    const run = this.run();
    return run.wentWrong ? resultReason(run, stoppedByOwner(run, this.task())) : null;
  });

  protected readonly time = computed(() => {
    const duration = this.run().durationMs;
    return duration === null ? '' : clockWord(duration / 1000);
  });

  protected readonly cost = computed(() => {
    const cost = this.run().costUsd;
    return cost === null ? '' : moneyWord(cost);
  });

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
