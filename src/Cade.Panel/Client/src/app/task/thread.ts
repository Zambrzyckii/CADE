import { Component, computed, input } from '@angular/core';

import type { DocumentNote, Note, Role } from '../api/answers';
import { Markdown } from '../markdown/markdown';
import { Avatar } from '../shared/avatar';
import { daysAgo, roleWord, timeWord } from '../shared/words';
import { AgentDocument } from './agent-document';

@Component({
  selector: 'cade-thread',
  imports: [AgentDocument, Avatar, Markdown],
  template: `
    @for (note of lines(); track note.key) {
      <article class="box doc" [class.mine]="note.face === 'you'">
        <div class="sender">
          <cade-avatar [who]="note.face" mode="small" />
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
            @if (note.face === 'you') {
              <p class="pre">{{ note.text }}</p>
            } @else {
              <cade-markdown [text]="note.text" />
            }
          }
          @if (note.document) {
            <cade-agent-document [note]="note.document" />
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

function lineOf({ who, at, command, text, document }: Note) {
  const face = faceOf(who, document);
  const attempt = document?.attempt ?? null;
  return {
    key: document?.run ?? `${who} ${at}`,
    face,
    name: face === 'you' ? 'You' : roleWord(face),
    when: attempt === null ? whenWord(at) : `${whenWord(at)}, attempt ${attempt}`,
    command: command === null || command === 'answer' ? null : `/${command}`,
    text,
    document,
  };
}

function faceOf(who: Note['who'], document: DocumentNote | null): Role | 'cade' | 'you' {
  if (document) {
    return document.role;
  }

  return who === 'you' ? 'you' : 'cade';
}

function whenWord(at: string): string {
  const time = `at ${timeWord(at)}`;
  const days = daysAgo(at);
  if (days <= 0) {
    return time;
  }

  return days === 1 ? `yesterday ${time}` : `${days} days ago ${time}`;
}
