import { Component, computed, input } from '@angular/core';

import type { Note } from '../api/answers';
import { Markdown } from '../markdown/markdown';
import { Avatar } from '../shared/avatar';
import { daysAgo, timeWord } from '../shared/words';

@Component({
  selector: 'cade-thread',
  imports: [Avatar, Markdown],
  template: `
    @for (note of lines(); track $index) {
      <article class="box doc" [class.mine]="note.who === 'you'">
        <div class="sender">
          <cade-avatar [who]="note.who" mode="small" />
          <div>
            <p class="strong">{{ note.name }}</p>
            <p class="label">{{ note.when }}</p>
          </div>
        </div>
        <div class="letter">
          @if (note.command) {
            <div class="acts"><span class="chip">{{ note.command }}</span></div>
          }
          @if (note.text) {
            @if (note.who === 'you') {
              <p class="pre">{{ note.text }}</p>
            } @else {
              <cade-markdown [text]="note.text" />
            }
          }
        </div>
      </article>
    }
  `,
  host: { class: 'contents' },
})
export class Thread {
  readonly notes = input.required<Note[]>();

  protected readonly lines = computed(() => this.notes().map(lineOf));
}

function lineOf({ who, at, command, text }: Note) {
  return {
    who,
    name: who === 'you' ? 'You' : 'CADE',
    when: whenWord(at),
    command: command === null || command === 'answer' ? null : `/${command}`,
    text,
  };
}

function whenWord(at: string): string {
  const time = `at ${timeWord(at)}`;
  const days = daysAgo(at);
  if (days <= 0) {
    return time;
  }

  return days === 1 ? `yesterday ${time}` : `${days} days ago ${time}`;
}
