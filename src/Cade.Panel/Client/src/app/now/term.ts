import { Component, computed, inject, input, linkedSignal } from '@angular/core';

import { RunFeed } from '../api/run-feed';
import { Call, callsOf } from '../shared/turns';

const lines = 3;

@Component({
  selector: 'cade-term',
  template: `
    @let newest = fresh();
    @for (call of calls(); track call.seq) {
      <div class="ln" [class.new]="call.seq === newest">
        <b>{{ call.verb }}</b><code>{{ call.detail }}</code>
        @if (call.state === 'running') {
          <span class="res soft"><span class="dotdot" aria-hidden="true"><i></i><i></i><i></i></span></span>
        } @else if (call.state === 'failed') {
          <span class="res bad">failed</span>
        }
      </div>
    } @empty {
      <div class="ln soft">{{ quiet() ?? empty() }}</div>
    }
  `,
  host: { class: 'term' },
})
export class Term {
  readonly run = input.required<string | null>();
  readonly checking = input.required<boolean>();
  readonly liveEvents = input.required<boolean>();
  readonly interrupted = input.required<boolean>();

  private readonly feed = inject(RunFeed).followOf(this.run);

  protected readonly quiet = computed(() => {
    if (!this.liveEvents()) {
      return 'No live events';
    }

    return this.checking() ? 'The checks send no live steps. Their result shows up here.' : null;
  });

  protected readonly empty = computed(() =>
    this.interrupted() && this.run() === null ? 'The worker stopped while it ran.' : 'Waits for the first step',
  );

  protected readonly calls = computed(() => (this.quiet() ? [] : callsOf(this.feed().events).slice(-lines)));

  /** The number of the line that came last after the first paint, which slides in. */
  protected readonly fresh = linkedSignal<Call[], number | null>({
    source: this.calls,
    computation: (calls, previous) => {
      const last = calls.at(-1)?.seq;
      if (!previous || last === undefined) {
        return null;
      }

      return previous.source.some(call => call.seq === last) ? previous.value : last;
    },
  });
}
