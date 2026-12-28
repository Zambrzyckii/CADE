import type { TaskLine } from './answers';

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
}
export interface PullRequestFacts {
  headBranch: string;
  baseBranch: string;
  head: string;
  draft: boolean;
  checks: CommitChecks | null;
}
