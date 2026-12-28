import { Component, computed, input, output } from '@angular/core';

import type { NowResponse } from '../api/answers';
import type { RepositoryLine } from '../api/repository-answers';
import { workingAgentsOf } from '../shared/working-agents';
import { countForms, formOf } from './item-words';

@Component({
  selector: 'cade-repository-list',
  template: `
    <div class="repolist">
      @for (card of cards(); track card.repository) {
        <button
          class="repo"
          type="button"
          [attr.aria-pressed]="card.repository === picked()"
          (click)="chosen.emit(card.repository)">
          <span class="rname">{{ card.repository }}<span class="chip push">{{ card.branch }}</span></span>
          <span class="counts">
            @for (line of card.counts; track line.words) {
              <span [class]="line.dot">
                @if (line.dot) {
                  <i></i>
                }
                <b>{{ line.count }}</b> {{ line.words }}
              </span>
            }
          </span>
        </button>
      }
    </div>
  `,
  host: { class: 'contents' },
})
export class RepositoryList {
  readonly repositories = input.required<RepositoryLine[]>();
  readonly now = input<NowResponse>();
  readonly picked = input.required<string>();

  readonly chosen = output<string>();

  protected readonly cards = computed(() => {
    const now = this.now();
    return this.repositories().map(line => cardOf(line, now ? workingAgentsOf(now, line.repository) : 0));
  });
}

function cardOf({ repository, branch, openIssues, openPullRequests, decisionsWaiting }: RepositoryLine, agents: number) {
  const counts = [
    { count: openIssues, words: formOf(openIssues, countForms.issues), dot: '' },
    { count: openPullRequests, words: formOf(openPullRequests, countForms.pulls), dot: '' },
  ];
  if (agents > 0) {
    counts.push({ count: agents, words: formOf(agents, countForms.agents), dot: 't-work' });
  }

  if (decisionsWaiting > 0) {
    counts.push({ count: decisionsWaiting, words: formOf(decisionsWaiting, countForms.decisions), dot: 't-wait' });
  }

  return { repository, branch, counts };
}
