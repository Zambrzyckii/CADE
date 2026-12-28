import { Component, computed, input, linkedSignal, output } from '@angular/core';

import type { ItemOffer } from '../api/repository-answers';
import { itemKey, itemSender } from '../shared/item-sender';
import { commentBoxWords, commentWords } from './item-words';

@Component({
  selector: 'cade-item-comment',
  template: `
    @if (offer().takes.includes('comment')) {
      <div class="part">
        <textarea
          #field
          class="field text"
          rows="3"
          [placeholder]="words.hint"
          [attr.aria-label]="box().name"
          [value]="text()"
          (input)="text.set(field.value)"></textarea>
        <p class="bad" role="alert" [hidden]="sender().refusal() === null">{{ sender().refusal() }}</p>
        <div class="acts">
          <button class="btn dark small" type="button" [disabled]="sender().sending() || !text().trim()" (click)="send()">
            {{ words.send }}
          </button>
        </div>
        <p class="label">{{ box().destination }}</p>
      </div>
    }
  `,
  host: { class: 'contents' },
})
export class ItemComment {
  readonly offer = input.required<ItemOffer>();

  readonly changed = output();

  protected readonly words = commentWords;

  private readonly item = computed(() => itemKey(this.offer()));
  protected readonly sender = linkedSignal({ source: this.item, computation: () => itemSender(this.offer) });
  protected readonly text = linkedSignal<string, string>({ source: this.item, computation: () => '' });

  protected readonly box = computed(() => commentBoxWords(this.offer().kind, this.offer().number));

  protected async send(): Promise<void> {
    const sender = this.sender();
    const { repository, number } = this.offer();
    const text = this.text();
    if (!(await sender.send(repository, number, { kind: 'comment', text }))) {
      return;
    }

    if (sender === this.sender() && this.text() === text) {
      this.text.set('');
    }

    this.changed.emit();
  }
}
