import { Component, computed, input } from '@angular/core';

import type { DocumentAnswer, DocumentNote } from '../api/answers';
import { readOnce } from '../api/read-once';
import { Markdown } from '../markdown/markdown';
import { goneWords, readingWords, refusalWords } from '../shared/document-words';

@Component({
  selector: 'cade-agent-document',
  imports: [Markdown],
  template: `
    @if (refusal(); as words) {
      <p class="soft">{{ words[0] }} {{ words[1] }}</p>
    } @else if (copy.value(); as answer) {
      <cade-markdown [text]="answer.text" [run]="note().run" [pictures]="answer.pictures" [breaks]="false" />
    } @else {
      <p class="soft">{{ copy.missing() ? goneWords : readingWords }}</p>
    }
  `,
  host: { class: 'contents' },
})
export class AgentDocument {
  readonly note = input.required<DocumentNote>();

  protected readonly copy = readOnce<DocumentAnswer>(() => pathOf(this.note()));
  protected readonly refusal = computed(() => {
    const { role, outcome } = this.note();
    return outcome === 'kept' ? null : refusalWords(role, outcome);
  });
  protected readonly readingWords = readingWords;
  protected readonly goneWords = goneWords;
}

function pathOf({ run, outcome }: DocumentNote): string | null {
  return outcome === 'kept' ? `/api/runs/${encodeURIComponent(run)}/document` : null;
}
