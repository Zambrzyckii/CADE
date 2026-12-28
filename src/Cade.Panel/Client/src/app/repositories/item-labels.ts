import { Component, computed, input, linkedSignal, output } from '@angular/core';

import type { ItemOffer } from '../api/repository-answers';
import { itemKey, itemSender } from '../shared/item-sender';
import { labelWords } from './item-words';

interface Picker {
  had: string[];
  ticked: string[];
}

@Component({
  selector: 'cade-item-labels',
  template: `
    @if (labels().length || offersPicker()) {
      <div class="acts">
        @for (label of labels(); track label) {
          <span class="chip">{{ label }}</span>
        }
        @if (offersPicker()) {
          <button class="link label" type="button" (click)="open()">{{ labels().length ? words.change : words.add }}</button>
        }
      </div>
    }
    @if (shown(); as picker) {
      @if (repositoryLabels().length) {
        <div class="acts">
          @for (name of repositoryLabels(); track name) {
            <button
              class="chip"
              type="button"
              [attr.aria-pressed]="picker.ticked.includes(name)"
              [disabled]="sender().sending()"
              (click)="tick(name)">
              {{ name }}
            </button>
          }
        </div>
      } @else {
        <p class="soft">{{ words.none }}</p>
      }
      <p class="bad" role="alert" [hidden]="sender().refusal() === null">{{ sender().refusal() }}</p>
      <div class="acts">
        <button class="btn main small" type="button" [disabled]="sender().sending() || unchanged()" (click)="save()">
          {{ words.save }}
        </button>
        <button class="btn dark small" type="button" [disabled]="sender().sending()" (click)="close()">{{ words.cancel }}</button>
      </div>
      <p class="label">{{ words.ownLabels }}</p>
    }
  `,
  host: { class: 'contents' },
})
export class ItemLabels {
  readonly offer = input.required<ItemOffer>();
  readonly labels = input.required<string[]>();
  readonly repositoryLabels = input.required<string[]>();

  readonly changed = output();

  protected readonly words = labelWords;

  private readonly item = computed(() => itemKey(this.offer()));
  protected readonly sender = linkedSignal({ source: this.item, computation: () => itemSender(this.offer) });
  private readonly picker = linkedSignal<string, Picker | null>({ source: this.item, computation: () => null });

  private readonly takes = computed(() => this.offer().takes.includes('change_labels'));
  protected readonly shown = computed(() => (this.takes() ? this.picker() : null));
  protected readonly offersPicker = computed(() => this.takes() && this.picker() === null);

  private readonly difference = computed(() => differenceOf(this.repositoryLabels(), this.picker()));
  protected readonly unchanged = computed(() => !this.difference().add.length && !this.difference().remove.length);

  protected open(): void {
    const carried = new Set(this.labels().map(label => label.toLowerCase()));
    const had = this.repositoryLabels().filter(name => carried.has(name.toLowerCase()));
    this.picker.set({ had, ticked: had });
  }

  protected close(): void {
    this.picker.set(null);
  }

  protected tick(name: string): void {
    this.picker.update(picker => picker && { ...picker, ticked: toggled(picker.ticked, name) });
  }

  protected async save(): Promise<void> {
    const sender = this.sender();
    const { repository, number } = this.offer();
    if (!(await sender.send(repository, number, { kind: 'change_labels', ...this.difference() }))) {
      return;
    }

    if (sender === this.sender()) {
      this.close();
    }

    this.changed.emit();
  }
}

function toggled(ticked: string[], name: string): string[] {
  return ticked.includes(name) ? ticked.filter(one => one !== name) : [...ticked, name];
}

function differenceOf(names: string[], picker: Picker | null): { add: string[]; remove: string[] } {
  if (!picker) {
    return { add: [], remove: [] };
  }

  const { had, ticked } = picker;
  return {
    add: names.filter(name => ticked.includes(name) && !had.includes(name)),
    remove: names.filter(name => had.includes(name) && !ticked.includes(name)),
  };
}
