import { Component, computed, input, linkedSignal } from '@angular/core';

import type { Role, RunEventMessage, RunStatus } from '../api/answers';
import { Turn, turnsOf } from '../shared/turns';
import { TurnView } from './turn';

const lostWords = 'Some events were lost here. The run itself went on.';

// The live steps of one run, the oldest first.
@Component({
  selector: 'cade-feed',
  imports: [TurnView],
  template: `
    @for (turn of turns(); track turn.seq) {
      @if (turn.lostBefore) {
        <div class="lost" role="status">{{ lost }}</div>
      }
      <cade-turn
        [turn]="turn"
        [role]="role()"
        [live]="status() === 'live'"
        [newest]="$last"
        [freshAfter]="freshAfter()" />
    }
    @if (lostAtEnd()) {
      <div class="lost" role="status">{{ lost }}</div>
    }
    @switch (status()) {
      @case ('live') {
        <div class="working">
          The agent is working<span class="dotdot" aria-hidden="true"><i></i><i></i><i></i></span>
        </div>
      }
      @case ('ended') {
        <div class="working">The run has ended.</div>
      }
      @case ('interrupted') {
        <div class="working bad">The worker stopped here.</div>
      }
    }
  `,
  host: { class: 'feed' },
})
export class FeedView {
  readonly events = input.required<RunEventMessage[]>();
  readonly role = input.required<Role>();
  readonly status = input.required<RunStatus>();
  // The panel misses events of the run. Where no turn shows the place, the line stands at the end.
  readonly gaps = input.required<boolean>();
  readonly freshAfter = input.required<number>();

  protected readonly lost = lostWords;

  protected readonly turns = linkedSignal<RunEventMessage[], Turn[]>({
    source: this.events,
    computation: (events, previous) => keepingUnchanged(turnsOf(events), previous?.value ?? []),
  });

  protected readonly lostAtEnd = computed(() => this.gaps() && !this.turns().some(turn => turn.lostBefore));
}

// A turn that a new event did not touch stays the same object, so its component is not drawn again.
function keepingUnchanged(turns: Turn[], before: Turn[]): Turn[] {
  const known = new Map(before.map(turn => [turn.seq, turn]));
  return turns.map(turn => {
    const old = known.get(turn.seq);
    return old && isSame(old, turn) ? old : turn;
  });
}

function isSame(one: Turn, other: Turn): boolean {
  return (
    one.say === other.say &&
    one.lostBefore === other.lostBefore &&
    one.calls.length === other.calls.length &&
    one.calls.every((call, at) => call.seq === other.calls[at].seq && call.state === other.calls[at].state)
  );
}
