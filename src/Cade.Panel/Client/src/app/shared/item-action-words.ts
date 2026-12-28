import type {
  CommitChecks,
  ItemActionKind,
  ItemActionState,
  ItemHold,
  ItemKind,
  MergeFacts,
} from '../api/repository-answers';
import type { Tone } from './tones';

const shortCommitLength = 7;

export const actionNames: Record<ItemActionKind, string> = {
  merge: 'Merge pull request',
  close_pull_request: 'Close without a merge',
  close_issue: 'Close the issue',
  reject_finding: 'Reject the finding',
  comment: 'Comment',
  change_labels: 'Change the labels',
  start: 'Give it to CADE',
};

export const makeTaskWords = 'Make it a task';

export const sentPills: Record<ItemActionState, { tone: Tone; words: string }> = {
  waiting: { tone: 'wait', words: 'The action waits for the worker' },
  done: { tone: 'good', words: 'Done on GitHub' },
  failed: { tone: 'bad', words: 'Not done' },
};

export const decisionWords = {
  openComment: 'Open the comment',
  openOnGitHub: 'Open on GitHub',
  readAgain: 'The item shows its new state once the worker has read it again.',
  seeChanges: 'See the changes on GitHub',
  yes: 'Yes, merge it',
  notNow: 'Not now',
  pullRequestChanged: 'The pull request changed while the question was open. Read it again before you merge.',
};

const checkedWords: Partial<Record<CommitChecks, string>> = {
  passed: 'Its checks passed.',
  none: 'No check ran on this commit, so nothing checked it.',
};

export function holdWords(hold: ItemHold, kind: ItemKind): string {
  switch (hold) {
    case 'cade_works':
      return 'CADE still works on this pull request. You can merge or close it when its task waits for you.';
    case 'other_account':
      return kind === 'issue'
        ? 'CADE does not work on this issue. It takes only issues that your account opened.'
        : 'CADE merges only pull requests that your account opened. Merge this one on GitHub.';
    case 'draft':
      return 'It is a draft. Mark it as ready on GitHub first.';
    case 'checks_failed':
      return 'A check of this commit failed.';
    case 'checks_running':
      return 'The checks of this commit still run.';
    case 'checks_not_read':
      return 'CADE could not read the checks of this commit, so it offers no merge.';
    case 'labelled':
      return (
        'This issue has the label agent, and CADE has not made a task of it. ' +
        'An issue becomes a task only when it passes the readiness check.'
      );
  }
}

export function shortCommit(head: string): string {
  return head.slice(0, shortCommitLength);
}

export function questionWords(number: number, repository: string, merge: MergeFacts) {
  return {
    heading: `Merge pull request #${number} of ${repository} into ${merge.baseBranch}?`,
    commit: `Commit ${shortCommit(merge.head)}.`,
    checks: merge.checks === null ? null : (checkedWords[merge.checks] ?? null),
    gate: merge.gate === null ? 'CADE did not review this pull request.' : `The gate put it in the category ${merge.gate}.`,
    reviewer: reviewerWords(merge),
  };
}

function reviewerWords({ gate, readThisCommit }: MergeFacts): string | null {
  if (gate === null || readThisCommit === null) {
    return null;
  }

  return readThisCommit ? 'The reviewer read this commit.' : 'The reviewer read an older commit.';
}
