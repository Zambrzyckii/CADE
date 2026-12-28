import { Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';

import type { Card } from '../api/answers';
import type { ItemOffer } from '../api/repository-answers';
import { Avatar } from '../shared/avatar';
import { fromHere } from '../shared/back-link';
import { CommandBox } from '../shared/command-box';
import { ItemDecision } from '../shared/item-decision';
import { roleWord, waitWord, whereWords } from '../shared/words';

@Component({
  selector: 'cade-decision-card',
  imports: [Avatar, CommandBox, ItemDecision, RouterLink],
  template: `
    <div class="top">
      <span class="pill" [class]="'t-' + pill().tone">{{ pill().words }}</span>
      <span class="label push">waits {{ waited() }}</span>
    </div>
    <div>
      @if (card().task; as task) {
        <h2 [style.view-transition-name]="'task-' + task.key">
          <a [routerLink]="['/tasks', task.key]" [state]="fromHere()">{{ task.title }}</a>
        </h2>
      }
      <p class="label">{{ where() }}</p>
    </div>
    @if (quote().length) {
      <div class="quote">
        <cade-avatar [who]="card().who" mode="small" />
        <div>
          <p class="label">{{ roleWord(card().who) }}</p>
          @for (line of quote(); track $index) {
            <p>{{ line }}</p>
          }
          @if (card().path) {
            <p><code>{{ card().path }}</code></p>
          }
        </div>
      </div>
    }
    @if (card().children.length) {
      <ol class="kids">
        @for (child of card().children; track $index) {
          <li>
            <span class="no">{{ $index + 1 }}</span>
            <span>{{ child.title }}</span>
            <span class="chip">{{ child.kind }}</span>
          </li>
        }
      </ol>
    }
    @switch (card().kind) {
      @case ('question') {
        @if (card().link) {
          <p class="soft fs16">Your answer goes to the issue as a comment.</p>
        }
      }
      @case ('merge') {
        @if (card().item) {
          <p class="soft fs16">Merge it here or on GitHub when you agree.</p>
        } @else {
          <p class="soft fs16">Merge it on GitHub when you agree.</p>
        }
      }
      @case ('split') {
        @if (card().link) {
          <p class="soft fs16">
            An approval goes to the issue as <span class="chip">/approve</span>, and a refusal as
            <span class="chip">/reject</span>.
          </p>
        }
      }
      @case ('failure') {
        @if (card().link) {
          <p class="soft fs16">A retry goes to the issue as <span class="chip">/retry</span>.</p>
        }
      }
      @case ('finding') {
        @if (card().item) {
          <p class="soft fs16">Make it a task, or reject the finding.</p>
        } @else {
          <p class="soft fs16">Close the issue, or make it a task with the label <span class="chip">agent</span>.</p>
        }
      }
    }
    @if (card().item; as item) {
      <cade-item-decision class="contents" [offer]="item" (changed)="changed.emit()" />
    }
    @if (card().commands; as offer) {
      @if (card().task; as task) {
        <cade-command-box [task]="task.key" [offer]="offer" [open]="false" (changed)="changed.emit()" />
      }
    }
    <div class="foot">
      @if (jump(); as query) {
        <a class="btn main small" routerLink="/repositories" [queryParams]="query" [state]="fromHere()">
          {{ opening() }}
        </a>
      } @else if (card().link; as link) {
        <a class="btn main small" [href]="link" target="_blank" rel="noreferrer">{{ opening() }}</a>
      }
      @if (card().task; as task) {
        <a class="link" [routerLink]="['/tasks', task.key]" [state]="fromHere()">See the whole task</a>
      } @else {
        <a class="link" routerLink="/night" [state]="fromHere()">See the night</a>
      }
    </div>
  `,
  host: { role: 'article', class: 'need', '[class]': "'t-' + pill().tone" },
})
export class DecisionCard {
  readonly card = input.required<Card>();

  readonly changed = output();

  protected readonly fromHere = fromHere;
  protected readonly roleWord = roleWord;

  protected readonly pill = computed(() => pillOf(this.card()));
  // The time it shows moves on only with the poll, which brings a new card each time.
  protected readonly waited = computed(() => waitWord(this.card().since));
  protected readonly where = computed(() => whereWords(this.card().repository, this.card().task?.issue ?? null));
  protected readonly quote = computed(() => quoteOf(this.card()));

  protected readonly jump = computed(() => {
    const item = this.card().item;
    return item ? queryOf(item) : null;
  });

  protected readonly opening = computed(() => {
    const card = this.card();
    return card.kind === 'merge' ? `Open pull request #${card.pullRequest}` : 'Open the issue';
  });
}

function queryOf({ repository, kind, number }: ItemOffer) {
  return { at: repository, list: kind === 'pull_request' ? 'pulls' : 'issues', state: 'open', item: number };
}

function pillOf(card: Card): { tone: string; words: string } {
  switch (card.kind) {
    case 'question':
      return { tone: 'wait', words: 'The agent asked you a question' };
    case 'merge':
      return { tone: 'good', words: 'The pull request is ready for your merge' };
    case 'split':
      return { tone: 'wait', words: 'The planner proposes a split' };
    case 'failure':
      return { tone: 'bad', words: card.failedRungs.length ? 'The checks still failed' : 'Stopped and needs you' };
    case 'held-change':
      return { tone: 'wait', words: 'A change of the workflow is held' };
    case 'finding':
      return { tone: 'wait', words: 'The night found a problem' };
  }
}

function quoteOf(card: Card): string[] {
  switch (card.kind) {
    case 'question':
      return present(card.text ?? card.reason);
    case 'merge':
      return card.reviewReasons;
    case 'split':
      return [];
    case 'failure':
      return [...present(card.reason), ...(card.failedRungs.length ? card.failedRungs : card.reviewReasons)];
    case 'held-change':
      return present(card.reason);
    case 'finding':
      return present(card.text);
  }
}

function present(line: string | null): string[] {
  return line === null ? [] : [line];
}
