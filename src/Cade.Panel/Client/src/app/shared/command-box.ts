import { Component, computed, input, linkedSignal, output } from '@angular/core';

import type { CommandOffer } from '../api/answers';
import { CommandForm, commandSender } from './command-form';
import { WrittenKind, approvalWords, formWords, sentPill } from './command-words';
import { momentWord } from './words';

@Component({
  selector: 'cade-command-box',
  imports: [CommandForm],
  template: `
    @if (lastSent(); as last) {
      <div class="acts">
        <span class="pill" [class]="'t-' + last.tone">{{ last.words }}</span>
        @if (last.url) {
          <a class="link" [href]="last.url" target="_blank" rel="noreferrer">Open the comment</a>
        }
      </div>
      @if (last.error) {
        <p class="bad">{{ last.error }}</p>
      }
    }
    @if (retryHeldUntil(); as from) {
      <p class="label">You stopped this attempt. Retry is offered from {{ from }}, when the old run has ended.</p>
    }
    @for (kind of formKinds(); track kind) {
      @if (open() || opened() === kind) {
        <cade-command-form
          [task]="task()"
          [attempt]="offer().attempt"
          [kind]="kind"
          [number]="offer().number"
          [cancellable]="!open()"
          (sent)="taken()"
          (cancelled)="opened.set(null)" />
      } @else {
        <div class="acts">
          <button class="btn small" [class]="kind === 'fix' ? 'dark' : 'main'" type="button" (click)="opened.set(kind)">
            {{ formWords(kind, offer().number).opener }}
          </button>
        </div>
      }
    }
    @if (splitOffered()) {
      @if (opened() === 'reject') {
        <cade-command-form
          kind="reject"
          [task]="task()"
          [attempt]="offer().attempt"
          [number]="offer().number"
          [cancellable]="true"
          (sent)="taken()"
          (cancelled)="opened.set(null)" />
      } @else {
        @let approving = approvalWords(offer().number);
        @let sender = approval();
        <p class="bad" role="alert" [hidden]="sender.refusal() === null">{{ sender.refusal() }}</p>
        <div class="acts">
          <button class="btn main small" type="button" [disabled]="sender.sending()" (click)="approve()">
            {{ approving.send }}
          </button>
          <button class="btn dark small" type="button" [disabled]="sender.sending()" (click)="opened.set('reject')">
            {{ formWords('reject', offer().number).opener }}
          </button>
        </div>
        <p class="label">{{ approving.destination }}</p>
      }
    }
  `,
  host: { class: 'contents' },
})
export class CommandBox {
  readonly task = input.required<number>();
  readonly offer = input.required<CommandOffer>();
  readonly open = input.required<boolean>();

  readonly changed = output();

  protected readonly formWords = formWords;
  protected readonly approvalWords = approvalWords;

  private readonly sentSince = computed(() => this.offer().sent?.since ?? null);
  protected readonly approval = linkedSignal({ source: this.sentSince, computation: () => commandSender() });

  private readonly offered = computed(() => `${this.offer().attempt} ${this.offer().takes.join()}`);

  protected readonly opened = linkedSignal<string, WrittenKind | null>({ source: this.offered, computation: () => null });

  private readonly justSent = linkedSignal({ source: this.offer, computation: () => false });

  private readonly takes = computed(() => (this.justSent() ? [] : this.offer().takes));

  protected readonly formKinds = computed(() => this.takes().filter(kind => kind !== 'approve' && kind !== 'reject'));
  protected readonly splitOffered = computed(() => this.takes().includes('approve'));

  protected readonly lastSent = computed(() => {
    const sent = this.offer().sent;
    return sent ? { ...sentPill(sent.state), url: sent.url, error: sent.error } : null;
  });

  protected readonly retryHeldUntil = computed(() => {
    const from = this.offer().retryFrom;
    return from === null ? null : momentWord(from);
  });

  protected async approve(): Promise<void> {
    const command = { attempt: this.offer().attempt, kind: 'approve', text: '' } as const;
    if (await this.approval().send(this.task(), command)) {
      this.taken();
    }
  }

  protected taken(): void {
    this.opened.set(null);
    this.justSent.set(true);
    this.changed.emit();
  }
}
