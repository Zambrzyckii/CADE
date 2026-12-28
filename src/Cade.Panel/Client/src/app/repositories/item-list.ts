import { Component, computed, input, output } from '@angular/core';

import type { ItemLine, ItemsResponse, RepositoryLine } from '../api/repository-answers';
import { changedWords, emptyWords, failureWords, listWords, pillOf, readWords } from './item-words';

export type ListKey = 'issues' | 'pulls';
export type StateKey = 'open' | 'closed';

@Component({
  selector: 'cade-item-list',
  template: `
    <section class="box">
      <p class="label">{{ read().words }}</p>
      @if (read().failure; as failure) {
        <p class="bad">{{ failure }}</p>
      }
      <div class="listbar mt10">
        <div class="seg mt0" role="group" [attr.aria-label]="words.kinds">
          @for (kind of kinds(); track kind.key) {
            <button type="button" [attr.aria-pressed]="kind.key === list()" (click)="listed.emit(kind.key)">
              {{ kind.words }}<span class="label ml8">{{ kind.count }}</span>
            </button>
          }
        </div>
        <div class="seg mt0" role="group" [attr.aria-label]="words.states">
          @for (one of states; track one.key) {
            <button type="button" [attr.aria-pressed]="one.key === state()" (click)="stated.emit(one.key)">
              {{ one.words }}
            </button>
          }
        </div>
        <input
          #find
          class="field find"
          type="search"
          [placeholder]="words.hint"
          [attr.aria-label]="list() === 'issues' ? words.searchIssues : words.searchPulls"
          [value]="search()"
          (input)="searched.emit(find.value)" />
      </div>
      @if (shown(); as shown) {
        @if (shown.rows.length) {
          <div class="items">
            @for (row of shown.rows; track row.number) {
              <button
                class="item"
                type="button"
                [attr.aria-pressed]="row.number === item()"
                [hidden]="row.hidden"
                (click)="picked.emit(row.number)">
                <span class="no">#{{ row.number }}</span>
                <span class="what">{{ row.title }}</span>
                <span class="pill" [class]="'t-' + row.pill.tone">{{ row.pill.words }}</span>
                <span class="under">
                  @for (label of row.labels; track label) {
                    <span class="chip">{{ label }}</span>
                  }
                  <span class="label push">{{ row.changed }}</span>
                </span>
              </button>
            }
          </div>
        } @else {
          <p class="soft noitems">{{ shown.empty }}</p>
        }
        @if (shown.cut) {
          <p class="label mt10">{{ words.cut }}</p>
        }
      }
    </section>
  `,
  host: { class: 'contents' },
})
export class ItemList {
  readonly repository = input.required<RepositoryLine>();
  readonly list = input.required<ListKey>();
  readonly state = input.required<StateKey>();
  readonly answer = input<ItemsResponse>();
  readonly item = input<number | null>();
  readonly search = input.required<string>();

  readonly listed = output<ListKey>();
  readonly stated = output<StateKey>();
  readonly picked = output<number>();
  readonly searched = output<string>();

  protected readonly words = listWords;
  protected readonly states: { key: StateKey; words: string }[] = [
    { key: 'open', words: listWords.open },
    { key: 'closed', words: listWords.closed },
  ];

  protected readonly kinds = computed(() => kindsOf(this.repository()));

  protected readonly read = computed(() => {
    const { readAt, failedAt, failure } = this.repository();
    return { words: readWords(readAt), failure: failedAt === null ? null : failureWords(failedAt, failure) };
  });

  protected readonly shown = computed(() => {
    const answer = this.answer();
    if (!answer) {
      return null;
    }

    const text = this.search().trim().toLowerCase();
    return {
      rows: answer.items.map(line => rowOf(line, text)),
      empty: emptyWords(this.state(), this.list(), this.repository().repository),
      cut: answer.cut,
    };
  });
}

function kindsOf({ openIssues, openPullRequests }: RepositoryLine): { key: ListKey; words: string; count: number }[] {
  return [
    { key: 'issues', words: listWords.issues, count: openIssues },
    { key: 'pulls', words: listWords.pulls, count: openPullRequests },
  ];
}

function rowOf(line: ItemLine, text: string) {
  const { number, title, labels, changedAt } = line;
  return {
    number,
    title,
    labels,
    pill: pillOf(line),
    changed: changedWords(changedAt),
    hidden: !`#${number} ${title}`.toLowerCase().includes(text),
  };
}
