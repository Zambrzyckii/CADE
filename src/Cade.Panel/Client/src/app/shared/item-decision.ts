import { Component, computed, effect, input, linkedSignal, output } from '@angular/core';

import type { ItemActionKind, ItemOffer, MergeFacts, SendAction, SentItemAction } from '../api/repository-answers';
import { actionNames, decisionWords, holdWords, makeTaskWords, questionWords, sentPills } from './item-action-words';
import { itemKey, itemSender } from './item-sender';

interface Question {
  title: string;
  merge: MergeFacts;
  lines: ReturnType<typeof questionWords>;
}

const looks: Partial<Record<ItemActionKind, 'main' | 'dark'>> = {
  merge: 'main',
  close_pull_request: 'dark',
  start: 'main',
  reject_finding: 'dark',
  close_issue: 'dark',
};

@Component({
  selector: 'cade-item-decision',
  template: `
    <ng-content />
    @if (last(); as last) {
      <div class="acts">
        <span class="pill" [class]="'t-' + last.tone">{{ last.words }}</span>
        <span class="label">{{ last.name }}</span>
        @if (last.url) {
          <a class="link" [href]="last.url" target="_blank" rel="noreferrer">{{ last.linkWords }}</a>
        }
      </div>
      @if (last.note) {
        <p class="label">{{ last.note }}</p>
      }
      @if (last.error) {
        <p class="bad">{{ last.error }}</p>
      }
    }
    @if (hold(); as hold) {
      <p>{{ hold }}</p>
    }
    <p class="bad" role="alert" [hidden]="!closedByChange()">{{ words.pullRequestChanged }}</p>
    <p class="bad" role="alert" [hidden]="sender().refusal() === null">{{ sender().refusal() }}</p>
    @if (question(); as question) {
      <div class="ask">
        <p>{{ question.lines.heading }}</p>
        <p>{{ question.title }}</p>
        <p>
          {{ question.lines.commit }}
          <a class="link" [href]="question.merge.changesUrl" target="_blank" rel="noreferrer">{{ words.seeChanges }}</a>
        </p>
        @if (question.lines.checks; as checks) {
          <p>{{ checks }}</p>
        }
        <p>{{ question.lines.gate }}</p>
        @if (question.lines.reviewer; as reviewer) {
          <p>{{ reviewer }}</p>
        }
        @for (reason of question.merge.reviewReasons; track $index) {
          <p>{{ reason }}</p>
        }
        <div class="acts">
          <button class="btn main small" type="button" [disabled]="sender().sending()" (click)="confirm(question.merge)">
            {{ words.yes }}
          </button>
          <button class="btn dark small" type="button" [disabled]="sender().sending()" (click)="leave()">
            {{ words.notNow }}
          </button>
        </div>
      </div>
    } @else if (buttons().length) {
      <div class="acts">
        @for (button of buttons(); track button.kind) {
          <button
            class="btn small"
            [class]="button.look"
            type="button"
            [disabled]="sender().sending()"
            (click)="press(button.kind)">
            {{ button.words }}
          </button>
        }
      </div>
    }
  `,
  host: { '[hidden]': '!shows()' },
})
export class ItemDecision {
  readonly offer = input.required<ItemOffer>();

  readonly changed = output();

  protected readonly words = decisionWords;

  private readonly item = computed(() => itemKey(this.offer()));
  protected readonly sender = linkedSignal({ source: this.item, computation: () => itemSender(this.offer) });
  protected readonly question = linkedSignal<string, Question | null>({ source: this.item, computation: () => null });
  protected readonly closedByChange = linkedSignal<string, boolean>({ source: this.item, computation: () => false });

  private readonly justSent = linkedSignal({ source: this.offer, computation: () => false });

  protected readonly buttons = computed(() => (this.justSent() ? [] : buttonsOf(this.offer())));

  protected readonly hold = computed(() => {
    const { hold, kind } = this.offer();
    return hold === null ? null : holdWords(hold, kind);
  });

  protected readonly last = computed(() => lastOf(this.offer().sent));

  protected readonly shows = computed(() => {
    const offer = this.offer();
    return offer.hold !== null || offer.sent !== null || this.closedByChange() || buttonsOf(offer).length > 0;
  });

  constructor() {
    effect(() => {
      const offer = this.offer();
      const question = this.question();
      if (question && !this.sender().sending() && !stillTakes(offer, question.merge)) {
        this.question.set(null);
        this.closedByChange.set(true);
      }
    });
  }

  protected press(kind: ItemActionKind): void {
    this.closedByChange.set(false);
    if (kind !== 'merge') {
      void this.send({ kind });
      return;
    }

    const offer = this.offer();
    if (offer.merge) {
      this.question.set(questionOf(offer, offer.merge));
    }
  }

  protected leave(): void {
    this.question.set(null);
  }

  protected confirm({ head, baseBranch }: MergeFacts): void {
    void this.send({ kind: 'merge', head, baseBranch });
  }

  private async send(action: SendAction): Promise<void> {
    const sender = this.sender();
    const { repository, number } = this.offer();
    if (!(await sender.send(repository, number, action))) {
      return;
    }

    if (sender === this.sender()) {
      this.question.set(null);
      this.justSent.set(true);
    }

    this.changed.emit();
  }
}

function buttonsOf({ takes, finding }: ItemOffer) {
  return takes.flatMap(kind => {
    const look = looks[kind];
    const words = kind === 'start' && finding ? makeTaskWords : actionNames[kind];
    return look ? [{ kind, look, words }] : [];
  });
}

function questionOf({ repository, number, title }: ItemOffer, merge: MergeFacts): Question {
  return { title, merge, lines: questionWords(number, repository, merge) };
}

function stillTakes({ takes, merge }: ItemOffer, kept: MergeFacts): boolean {
  const sameCommit = merge?.head === kept.head && merge.baseBranch === kept.baseBranch;
  return takes.includes('merge') && sameCommit;
}

function lastOf(sent: SentItemAction | null) {
  if (!sent) {
    return null;
  }

  const { kind, state, url, error } = sent;
  return {
    ...sentPills[state],
    name: actionNames[kind],
    url,
    linkWords: kind === 'comment' ? decisionWords.openComment : decisionWords.openOnGitHub,
    note: state === 'done' ? decisionWords.readAgain : null,
    error,
  };
}
