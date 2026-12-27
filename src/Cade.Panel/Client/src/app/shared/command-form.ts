import { Component, computed, input, output, signal } from '@angular/core';

import type { CommandKind } from '../api/answers';
import { sendJson } from '../api/panel-api';
import { WrittenKind, formWords, noAnswerWords } from './command-words';

interface Command {
  attempt: number;
  kind: CommandKind;
  text: string;
}

export function commandSender() {
  let form = crypto.randomUUID();
  const sending = signal(false);
  const refusal = signal<string | null>(null);

  const send = async (task: number, command: Command): Promise<boolean> => {
    sending.set(true);
    refusal.set(null);
    let words: string | null;
    try {
      words = await sendJson(`/api/tasks/${task}/commands`, { ...command, form });
    } catch {
      words = noAnswerWords;
    }

    refusal.set(words);
    sending.set(false);
    if (words !== null) {
      return false;
    }

    form = crypto.randomUUID();
    return true;
  };

  return { sending: sending.asReadonly(), refusal: refusal.asReadonly(), send };
}

@Component({
  selector: 'cade-command-form',
  template: `
    <textarea
      #field
      class="field text"
      rows="3"
      [placeholder]="words().hint"
      [attr.aria-label]="words().field"
      [value]="text()"
      (input)="text.set(field.value)"></textarea>
    <p class="bad" role="alert" [hidden]="sender.refusal() === null">{{ sender.refusal() }}</p>
    <div class="acts">
      <button class="btn main small" type="button" [disabled]="sender.sending()" (click)="send()">{{ words().send }}</button>
      @if (cancellable()) {
        <button class="btn dark small" type="button" [disabled]="sender.sending()" (click)="cancelled.emit()">Cancel</button>
      } @else if (words().destination) {
        <span class="label">{{ words().destination }}</span>
      }
    </div>
    @if (words().consequence) {
      <p class="label">{{ words().consequence }}</p>
    }
  `,
  host: { class: 'contents' },
})
export class CommandForm {
  readonly task = input.required<number>();
  readonly attempt = input.required<number>();
  readonly kind = input.required<WrittenKind>();
  readonly number = input.required<number>();
  readonly cancellable = input.required<boolean>();

  readonly sent = output();
  readonly cancelled = output();

  protected readonly text = signal('');
  protected readonly sender = commandSender();
  protected readonly words = computed(() => formWords(this.kind(), this.number()));

  protected async send(): Promise<void> {
    const command = { attempt: this.attempt(), kind: this.kind(), text: this.text() };
    if (await this.sender.send(this.task(), command)) {
      this.sent.emit();
    }
  }
}
