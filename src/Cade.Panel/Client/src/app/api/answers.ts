import type { ItemOffer } from './repository-answers';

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
  // False also when no servers are named, which is no failure.
  liveEvents: boolean;
  brokerConfigured: boolean;
  onTheLine: ActiveTask[];
  waiting: number;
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
  // Null while the night has no outcome, because a run that works has no row.
  costUsd: number | null;
  findings: number;
  interrupted: boolean;
  run: LiveRun | null;
}

export interface DecisionsResponse { cards: Card[] }
export interface Card {
  kind: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | 'finding';
  since: string;
  // Null for a finding.
  task: TaskRef | null;
  repository: string;
  link: string | null;
  who: Role | 'cade';
  reason: string | null;
  text: string | null;
  path: string | null;
  failedRungs: string[];
  reviewReasons: string[];
  children: SplitChild[];
  pullRequest: number | null;
  commands: CommandOffer | null;
  item: ItemOffer | null;
}
export interface SplitChild { title: string; kind: string; dependsOn: number[] }

export type CommandKind = 'answer' | 'retry' | 'fix' | 'approve' | 'reject';
export type SentState = 'waiting' | 'posted' | 'unanswered' | 'failed';

export interface SentCommand {
  kind: CommandKind;
  state: SentState;
  since: string;
  error: string | null;
  url: string | null;
}

export interface CommandOffer {
  attempt: number;
  takes: CommandKind[];
  number: number;
  sent: SentCommand | null;
  retryFrom: string | null;
}

export interface AgentsResponse { runs: RunLine[] }
export interface RunLine {
  id: string;
  role: Role;
  // Null for a line of the checks.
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
  outcome: string | null;
  verdict: string | null;
  wentWrong: boolean;
  reason: string | null;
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
  timeline: Timeline | null;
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
  duplicateOf: number | null;
}

export interface TasksResponse { tasks: TaskLine[] }
export interface TaskLine {
  task: TaskRef;
  kind: string;
  state: string;
  mergeState: string | null;
  reason: string | null;
  // 0 to 5 for Queue, Agent, Checks, Review, Gate and Delivery, and 6 once the task left the line.
  step: number;
  waitsFor: 'question' | 'failure' | 'merge' | 'split' | 'held-change' | null;
  attempt: number;
  pullRequest: number | null;
  pullRequestUrl: string | null;
  runs: number;
  costUsd: number;
  createdAt: string;
  stateSince: string;
  interrupted: boolean;
  canStop: boolean;
  stoppedByOwner: boolean;
}

export interface TaskResponse {
  line: TaskLine;
  spec: string;
  attempts: Attempt[];
  commands: CommandOffer | null;
  notes: Note[];
  pullRequestText: string | null;
}
export interface Note {
  who: 'cade' | 'you' | 'agent';
  at: string;
  command: CommandKind | null;
  text: string;
  document: DocumentNote | null;
}
export type DocumentOutcome =
  | 'kept' | 'text_too_large' | 'not_text' | 'linked' | 'too_many_pictures' | 'picture_too_large'
  | 'not_a_picture' | 'picture_holds_secret' | 'not_stored';
export interface DocumentNote { role: Role; run: string; attempt: number | null; outcome: DocumentOutcome }
export interface DocumentAnswer { text: string; pictures: string[] }
export interface Attempt { number: number; runs: RunLine[]; question: string | null; timeline: Timeline | null }

export interface Timeline { startedAt: string; durationMs: number; bars: TimelineBar[] }
export interface TimelineBar {
  lane: 'stage' | 'run' | 'step' | 'delivery' | 'night';
  word: string;
  role: Role | null;
  startMs: number;
  durationMs: number;
  failed: boolean;
  stopped: boolean;
  open: boolean;
  run: string | null;
  readyMs: number | null;
  firstOutputMs: number | null;
}

export interface StatisticsResponse {
  period: 'today' | 'week' | 'month';
  slots: StatisticsSlot[];
  totals: Totals;
  before: Totals;
  roles: RoleSum[];
  stages: StageSum[];
  pullRequests: DecidedPullRequest[];
}
export interface StatisticsSlot { from: string; costUsd: number; wentWell: number; wentWrong: number }
export interface Totals {
  costUsd: number;
  runs: number;
  wentWrong: number;
  pullRequests: number;
  toPullRequestMs: number | null;
  answerWaitMs: number | null;
  decisionWaitMs: number | null;
}
export interface RoleSum { role: Role; runs: number; wentWrong: number; medianMs: number | null; costUsd: number }
export interface StageSum { state: string; times: number; medianMs: number; totalMs: number }
export interface DecidedPullRequest { number: number; decision: 'as-is' | 'changed' | 'closed' }

export interface RunResponse {
  line: RunLine;
  // Null for a run of a job, and for a run whose task the panel cannot name.
  task: TaskLine | null;
  repository: string | null;
  recordPath: string | null;
  eventsHeld: number;
  hasGaps: boolean;
}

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

export interface SettingsChange {
  id: number;
  role: Role;
  model: string;
  effort: string;
  maxTurns: number;
  maxBudgetUsd: number;
  timeoutSeconds: number;
  changedAt: string;
}

export interface RoleSettings {
  role: Role;
  model: string;
  effort: string;
  maxTurns: number;
  maxBudgetUsd: number;
  timeoutSeconds: number;
  basis: number | null;
  changedAt: string | null;
  fileModel: string;
  refusal: string | null;
}

export interface SettingsAnswer {
  recorded: boolean;
  roles: RoleSettings[];
  models: string[];
  efforts: string[];
  changes: SettingsChange[];
}

export interface SaveSettingsBody {
  roles: {
    role: Role;
    basis: number | null;
    model: string;
    effort: string;
    maxTurns: number | null;
    maxBudgetUsd: number | null;
    timeoutSeconds: number | null;
  }[];
}
