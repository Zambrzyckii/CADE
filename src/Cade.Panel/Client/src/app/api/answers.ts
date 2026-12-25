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

export interface NowResponse {
  /** False while the broker does not answer the panel, and when no servers are named. */
  liveEvents: boolean;
  /** False when no servers are named. */
  brokerConfigured: boolean;
  /** The queued, leased and delivering tasks. The one that entered its state first comes first. */
  onTheLine: ActiveTask[];
  /** The number of cards on Decisions. */
  waiting: number;
  /** One line for each repository of the newest night. */
  lastNights: NightLine[];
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
  /** The sum of its runs. Null while the night has no outcome, because a run that works has no row. */
  costUsd: number | null;
  /** The number of findings that the runs of this night wrote. */
  findings: number;
  interrupted: boolean;
  run: LiveRun | null;
}

export interface DecisionsResponse { cards: Card[] }
export interface Card {
  kind: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | 'finding';
  since: string;
  /** Null for a finding. */
  task: TaskRef | null;
  repository: string;
  /** Leads to the issue, or to the pull request for a merge. */
  link: string | null;
  /** Who wrote what the card quotes. */
  who: Role | 'cade';
  /** The state reason, the category of a merge or the reason of the triage. */
  reason: string | null;
  /** The question, or the text of the finding. */
  text: string | null;
  /** The file that a finding names. Null for every other card. */
  path: string | null;
  /** Each as "rung, summary". Empty unless the checks failed. */
  failedRungs: string[];
  /** The reasons of the reviewer of the attempt, or of the proposal run of a merge. */
  reviewReasons: string[];
  /** Empty unless kind is split. */
  children: SplitChild[];
  pullRequest: number | null;
}
export interface SplitChild { title: string; kind: string; dependsOn: number[] }

/** The live runs come first, then the newest first. */
export interface AgentsResponse { runs: RunLine[] }
export interface RunLine {
  id: string;
  role: Role;
  /** Null for a line of the checks. */
  kind: string | null;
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
  /** For the checks it is "passed" or "failed". */
  outcome: string | null;
  /** "approve" or "request_changes" for a review that stored one. */
  verdict: string | null;
  wentWrong: boolean;
  /** The error of the run, or the first failed rung. */
  reason: string | null;
  /** The run ended with a question. */
  asked: boolean;
  proposedSplit: boolean;
}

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
  /** The issue that the finding repeats. */
  duplicateOf: number | null;
}

export interface TasksResponse { tasks: TaskLine[] }
export interface TaskLine {
  task: TaskRef;
  kind: string;
  state: string;
  mergeState: string | null;
  reason: string | null;
  /** 0 to 5 for Queue, Agent, Checks, Review, Gate and Delivery, and 6 once the task left the line. */
  step: number;
  /** The kind of its card on Decisions. */
  waitsFor: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | null;
  attempt: number;
  pullRequest: number | null;
  pullRequestUrl: string | null;
  runs: number;
  costUsd: number;
  createdAt: string;
  stateSince: string;
  interrupted: boolean;
}

/** The panel answers 404 when it has no such task. The newest attempt comes first. */
export interface TaskResponse { line: TaskLine; spec: string; attempts: Attempt[] }
/** The runs and the checks of an attempt are in the order of their start. */
export interface Attempt { number: number; runs: RunLine[]; question: string | null }

/** The panel answers 404 when the run has no row and the panel holds no event of it. */
export interface RunResponse {
  line: RunLine;
  /** Null for a run of a job. */
  task: TaskLine | null;
  repository: string | null;
  recordPath: string | null;
  eventsHeld: number;
  /** A number is missing, or the run has a row and the panel holds events of it without the last one. */
  hasGaps: boolean;
}

/** A message of the method Follow of the hub at /hub/runs. */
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
