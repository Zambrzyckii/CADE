import { Component, input, linkedSignal, output, signal } from '@angular/core';

import { sendJson } from '../api/panel-api';
import { noAnswerWords } from './command-words';

@Component({
  selector: 'cade-stop-bar',
  template: `
    @if (asking()) {
      <div class="ask">
        <p>
          @if (queued()) {
            Stop this task before an agent takes it? It then waits for you.
          } @else {
            Stop attempt {{ attempt() }}? The agent ends within half a minute, and the task then waits for you.
          }
        </p>
        <div class="acts">
          <button class="btn dark small danger" type="button" [disabled]="sending()" (click)="stop()">Yes, stop it</button>
          <button class="btn dark small" type="button" [disabled]="sending()" (click)="open(false)">
            {{ queued() ? 'Leave it' : 'Let it work' }}
          </button>
        </div>
      </div>
    } @else {
      <div class="acts">
        <button class="btn dark small danger" type="button" [disabled]="sending()" (click)="open(true)">
          {{ queued() ? 'Stop the task' : 'Stop the agent' }}
        </button>
      </div>
    }
    <p class="bad mt12" role="alert" [hidden]="refusal() === null">{{ refusal() }}</p>
  `,
  host: { class: 'block' },
})
export class StopBar {
  readonly task = input.required<number>();
  readonly attempt = input.required<number>();
  readonly queued = input.required<boolean>();

  readonly changed = output();

  protected readonly asking = linkedSignal({ source: this.attempt, computation: () => false });
  protected readonly refusal = linkedSignal<number, string | null>({ source: this.attempt, computation: () => null });
  protected readonly sending = signal(false);

  protected open(asking: boolean): void {
    this.refusal.set(null);
    this.asking.set(asking);
  }

  protected async stop(): Promise<void> {
    this.sending.set(true);
    this.refusal.set(null);
    let words: string | null;
    try {
      words = await sendJson(`/api/tasks/${this.task()}/stop`, { attempt: this.attempt() });
    } catch {
      words = noAnswerWords;
    }

    this.refusal.set(words);
    this.sending.set(false);
    if (words === null) {
      this.asking.set(false);
      this.changed.emit();
    }
  }
}
