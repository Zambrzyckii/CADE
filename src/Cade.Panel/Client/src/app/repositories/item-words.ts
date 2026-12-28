import type { CommitChecks, ItemKind, ItemLine, ItemResponse } from '../api/repository-answers';
import { Tone, stateTone } from '../shared/tones';
import { countWord, moneyWord, stateWord, waitWord } from '../shared/words';

export type Forms = readonly [one: string, more: string];

export const frameWords = {
  heading: 'Your repositories',
  lead: 'Every issue and pull request of the repositories CADE watches, as it read them from GitHub on its last pass.',
  noRepository:
    'No repository has been read yet. The worker reads them once its setting Cade:RepositoryCopy:PollSeconds is above 0.',
};

export const countForms: Record<'issues' | 'pulls' | 'agents' | 'decisions', Forms> = {
  issues: ['open issue', 'open issues'],
  pulls: ['open pull request', 'open pull requests'],
  agents: ['agent works', 'agents work'],
  decisions: ['decision waits for you', 'decisions wait for you'],
};

export const listWords = {
  kinds: 'What to list',
  issues: 'Issues',
  pulls: 'Pull requests',
  states: 'Open or closed',
  open: 'Open',
  closed: 'Closed',
  hint: 'Search by title or number',
  searchIssues: 'Search the issues',
  searchPulls: 'Search the pull requests',
  cut: 'Only the 500 with the highest numbers are listed.',
};

export const paneWords = {
  nothing: 'Nothing is picked.',
  pickAnother: 'Pick another list or another repository.',
  noText: 'It has no text.',
  branch: 'Branch',
  into: 'into',
  commit: 'Commit',
  checks: 'Checks',
  draft: 'Draft',
  task: 'Task',
  inCade: 'In CADE',
  seeTask: 'See the task',
  openOnGitHub: 'Open on GitHub',
};

const checkPills: Record<CommitChecks, { tone: Tone; words: string }> = {
  passed: { tone: 'good', words: 'Passed' },
  failed: { tone: 'bad', words: 'Failed' },
  running: { tone: 'work', words: 'Running' },
  none: { tone: 'idle', words: 'No check ran' },
};

export function formOf(count: number, [one, more]: Forms): string {
  return count === 1 ? one : more;
}

export function readWords(readAt: string | null): string {
  return readAt === null ? 'Not read from GitHub yet.' : `Read from GitHub ${waitWord(readAt)} ago.`;
}

export function failureWords(failedAt: string, failure: string | null): string {
  const words = `The last reading failed ${waitWord(failedAt)} ago.`;
  return failure === null ? words : `${words} ${failure}`;
}

export function emptyWords(state: 'open' | 'closed', list: 'issues' | 'pulls', repository: string): string {
  return `No ${state} ${list === 'issues' ? 'issues' : 'pull requests'} in ${repository}.`;
}

export function changedWords(changedAt: string): string {
  return `changed ${waitWord(changedAt)} ago`;
}

export function pillOf({ task, finding, state }: ItemLine): { tone: Tone; words: string } {
  if (task) {
    return { tone: stateTone(task), words: stateWord(task) };
  }

  if (finding) {
    return state === 'open' ? { tone: 'wait', words: 'A night finding' } : { tone: 'idle', words: 'A rejected finding' };
  }

  if (state === 'merged') {
    return { tone: 'idle', words: 'Merged' };
  }

  return { tone: 'idle', words: state === 'open' ? 'Not a task' : 'Closed' };
}

export function bylineWords({ repository, openedBy, author, line }: ItemResponse): string {
  const opener = { you: 'you', cade: 'CADE', other: author }[openedBy];
  return `${repository}, ${kindWord(line.kind)} #${line.number}, opened by ${opener}`;
}

export function checksPill(checks: CommitChecks | null): { tone: Tone; words: string } {
  return checks === null ? { tone: 'idle', words: 'Not read' } : checkPills[checks];
}

export function runsWords(runs: number, costUsd: number): string {
  if (runs === 0) {
    return 'No agent has started on it yet.';
  }

  return `${countWord(runs, 'run')} so far, ${moneyWord(costUsd)} spent.`;
}

export function taskLinkWords(title: string, issue: number | null): string {
  return issue === null ? title : `${title}, issue #${issue}`;
}

function kindWord(kind: ItemKind): string {
  return kind === 'issue' ? 'issue' : 'pull request';
}
