export interface TaskRef {
  key: number;
  id: string;
  title: string;
  repository: string;
  issue: number | null;
  issueUrl: string | null;
}
export interface LiveRun { id: string; kind: string; model: string; startedAt: string }
export type Role = 'writer' | 'reviewer' | 'planner' | 'sweep' | 'triage' | 'checks';
export type RunStatus = 'live' | 'interrupted' | 'ended';

// GET /api/now
export interface NowResponse {
  liveEvents: boolean; // false while the broker does not answer the panel, or no servers are named
  brokerConfigured: boolean; // false when no servers are named
  onTheLine: ActiveTask[]; // queued, leased and delivering tasks, the one that entered its state first comes first
  waiting: number; // the number of cards on Decisions
  lastNights: NightLine[]; // one line for each repository of the newest night
}
export interface ActiveTask {
  task: TaskRef;
  kind: string;
  state: string;
  step: number;
  attempt: number;
  stateSince: string;
  interrupted: boolean;
  run: LiveRun | null;
}
export interface NightLine {
  job: number;
  repository: string;
  night: string;
  outcome: string | null;
  runsStarted: number;
  costUsd: number | null; // the sum of its runs, null while the night has no outcome, because a run that works has no row
  findings: number; // the findings that the runs of this night wrote
  interrupted: boolean;
  run: LiveRun | null;
}

// GET /api/decisions
export interface DecisionsResponse { cards: Card[] }
export interface Card {
  kind: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | 'finding';
  since: string;
  task: TaskRef | null; // null for a finding
  repository: string;
  link: string | null; // the issue, or the pull request for a merge
  who: Role | 'cade'; // who wrote what the card quotes
  reason: string | null; // the state reason, the category of a merge, the reason of the triage
  text: string | null; // the question, or the text of the finding
  path: string | null; // the file that a finding names, null for every other card
  failedRungs: string[]; // each as "rung, summary", empty unless the checks failed
  reviewReasons: string[]; // the reasons of the reviewer of the attempt, or of the proposal run of a merge
  children: SplitChild[]; // empty unless kind is split
  pullRequest: number | null;
}
export interface SplitChild { title: string; kind: string; dependsOn: number[] }

// GET /api/agents
export interface AgentsResponse { runs: RunLine[] } // live ones first, then the newest first
export interface RunLine {
  id: string;
  role: Role;
  kind: string | null; // kind is null for a line of the checks
  task: TaskRef | null;
  job: number | null;
  attempt: number | null;
  model: string | null;
  startedAt: string;
  durationMs: number | null;
  costUsd: number | null;
  turns: number | null;
  toolCalls: number | null;
  status: RunStatus;
  outcome: string | null; // outcome is "passed" or "failed" for the checks
  verdict: string | null; // "approve" or "request_changes" for a review that stored one
  wentWrong: boolean;
  reason: string | null; // the error of the run, or the first failed rung
  // the run ended with a question, or with a split
  asked: boolean;
  proposedSplit: boolean;
}

// GET /api/nights
export interface NightsResponse { nights: Night[] }
export interface Night {
  line: NightLine;
  windowStart: string;
  windowEnd: string;
  progress: string;
  reason: string | null;
  finishedAt: string | null;
  runs: RunLine[];
  findings: Finding[];
}
export interface Finding {
  key: number;
  text: string;
  path: string | null;
  category: string | null;
  verdict: string | null;
  reason: string | null;
  issue: number | null;
  issueUrl: string | null;
  duplicateOf: number | null; // duplicateOf is the issue it repeats
}

// GET /api/tasks
export interface TasksResponse { tasks: TaskLine[] }
export interface TaskLine {
  task: TaskRef;
  kind: string;
  state: string;
  mergeState: string | null;
  reason: string | null;
  step: number; // 0 to 5 for Queue, Agent, Checks, Review, Gate and Delivery, 6 once the task left the line
  waitsFor: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | null; // the kind of its card on Decisions
  attempt: number;
  pullRequest: number | null;
  pullRequestUrl: string | null;
  runs: number;
  costUsd: number;
  createdAt: string;
  stateSince: string;
  interrupted: boolean;
}

// GET /api/tasks/{key}, 404 when no such task
export interface TaskResponse { line: TaskLine; spec: string; attempts: Attempt[] } // the newest attempt first
// The runs and checks of an attempt are in the order of their start.
export interface Attempt { number: number; runs: RunLine[]; question: string | null }

// GET /api/runs/{id}, 404 when the run has no row and the panel holds no event of it
export interface RunResponse {
  line: RunLine;
  task: TaskLine | null; // task is null for a run of a job
  repository: string | null;
  recordPath: string | null;
  eventsHeld: number;
  hasGaps: boolean; // a number is missing, or the run has a row and the panel holds events of it without the last one
}

// The hub /hub/runs, method Follow
export interface RunEventMessage {
  seq: number;
  at: string;
  type: 'run-started' | 'agent-said' | 'tool-called' | 'tool-returned' | 'run-finished';
  text?: string;
  call?: string;
  tool?: string;
  detail?: string;
  failed?: boolean;
  kind?: string;
  model?: string;
  outcome?: string;
  durationMs?: number;
  turns?: number;
  costUsd?: number;
}
