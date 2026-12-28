import type { CommandOffer, TaskLine } from './answers';

export type ItemKind = 'issue' | 'pull_request';
export type ItemState = 'open' | 'closed' | 'merged';
export type CommitChecks = 'none' | 'running' | 'passed' | 'failed';

export interface RepositoriesResponse { repositories: RepositoryLine[] }
export interface RepositoryLine {
  repository: string;
  branch: string;
  openIssues: number;
  openPullRequests: number;
  decisionsWaiting: number;
  readAt: string | null;
  failedAt: string | null;
  failure: string | null;
}

export interface ItemsResponse { items: ItemLine[]; cut: boolean }
export interface ItemLine {
  number: number;
  kind: ItemKind;
  state: ItemState;
  title: string;
  labels: string[];
  changedAt: string;
  finding: boolean;
  task: TaskLine | null;
}

export interface ItemResponse {
  line: ItemLine;
  repository: string;
  url: string;
  text: string;
  author: string;
  openedBy: 'you' | 'cade' | 'other';
  pullRequest: PullRequestFacts | null;
  repositoryLabels: string[];
  offer: ItemOffer;
  commands: CommandOffer | null;
}
export interface PullRequestFacts {
  headBranch: string;
  baseBranch: string;
  head: string;
  draft: boolean;
  checks: CommitChecks | null;
}

export type ItemActionKind =
  | 'merge'
  | 'close_pull_request'
  | 'close_issue'
  | 'reject_finding'
  | 'comment'
  | 'change_labels'
  | 'start';
export type ItemActionState = 'waiting' | 'done' | 'failed';
export type ItemHold =
  | 'cade_works'
  | 'other_account'
  | 'draft'
  | 'checks_failed'
  | 'checks_running'
  | 'checks_not_read'
  | 'labelled';

export interface ItemOffer {
  repository: string;
  number: number;
  kind: ItemKind;
  title: string;
  finding: boolean;
  takes: ItemActionKind[];
  hold: ItemHold | null;
  merge: MergeFacts | null;
  sent: SentItemAction | null;
}
export interface MergeFacts {
  head: string;
  baseBranch: string;
  checks: CommitChecks | null;
  gate: string | null;
  reviewReasons: string[];
  readThisCommit: boolean | null;
  changesUrl: string;
}
export interface SentItemAction {
  kind: ItemActionKind;
  state: ItemActionState;
  since: string;
  error: string | null;
  url: string | null;
}
export interface SendAction {
  kind: ItemActionKind;
  text?: string;
  add?: string[];
  remove?: string[];
  head?: string;
  baseBranch?: string;
}
