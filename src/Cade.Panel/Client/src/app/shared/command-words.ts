import type { CommandKind, SentState } from '../api/answers';

export type WrittenKind = Exclude<CommandKind, 'approve'>;

export interface FormWords {
  title: string;
  field: string;
  hint: string;
  opener: string;
  send: string;
  destination: string | null;
  consequence: string | null;
}

export const noAnswerWords = 'The panel did not answer. Try again.';

const rejectionWords =
  'The planner plans again with your reason. A second rejection stops the epic, and you write the issues yourself.';

export function formWords(kind: WrittenKind, number: number): FormWords {
  switch (kind) {
    case 'answer':
      return {
        title: 'Your answer',
        field: 'Your answer',
        hint: 'Write your answer',
        opener: 'Answer',
        send: 'Send the answer',
        destination: `It goes to issue #${number} as your comment.`,
        consequence: null,
      };
    case 'retry':
      return {
        title: 'Try again',
        field: 'Try again',
        hint: 'A hint for the next attempt, if you have one',
        opener: 'Retry',
        send: 'Retry',
        destination: `It goes to issue #${number} as /retry with your hint.`,
        consequence: null,
      };
    case 'fix':
      return {
        title: 'Ask for a fix',
        field: 'Ask for a fix',
        hint: `What should the agent change in pull request #${number}`,
        opener: 'Request a fix',
        send: 'Request a fix',
        destination: `It goes to pull request #${number} as /fix with your text.`,
        consequence: null,
      };
    case 'reject':
      return {
        title: 'Your decision on the split',
        field: 'Your reason',
        hint: 'Why you reject this split',
        opener: 'Reject',
        send: 'Reject the split',
        destination: null,
        consequence: rejectionWords,
      };
  }
}

export function approvalWords(number: number): { send: string; destination: string } {
  return {
    send: 'Approve the split',
    destination: `An approval goes to issue #${number} as /approve and opens the proposed issues.`,
  };
}

export function sentPill(state: SentState): { tone: 'wait' | 'bad'; words: string } {
  switch (state) {
    case 'waiting':
      return { tone: 'wait', words: 'Waits for the worker' };
    case 'posted':
      return { tone: 'wait', words: 'On GitHub, waits for the poller' };
    case 'unanswered':
      return { tone: 'bad', words: 'CADE has not taken it' };
    case 'failed':
      return { tone: 'bad', words: 'Not sent' };
  }
}
