import type { Finding, NightLine, Role, RunLine } from '../api/answers';

const stateWords = new Map([
  ['queued', 'Waits for an agent'],
  ['running', 'An agent works'],
  ['fixing', 'An agent fixes the change'],
  ['verifying', 'The checks run'],
  ['reviewing', 'In review'],
  ['gated', 'At the gate'],
  ['awaiting_answer', 'Asked you a question'],
  ['delivering', 'Opens the pull request'],
]);

const outcomeWords = new Map([
  ['committed', 'Changes committed'],
  ['planned', 'Finished'],
  ['swept', 'Finished'],
  ['triaged', 'Finished'],
  ['passed', 'Passed'],
  ['failed', 'Failed'],
  ['timed_out', 'The agent ran out of time'],
  ['no_changes', 'Changed nothing'],
  ['agent_failed', 'The agent failed'],
  ['orchestrator_error', 'CADE failed'],
  ['secret_detected', 'Stopped, a secret was found'],
  ['cancelled', 'Stopped'],
  ['branch_moved', 'The branch moved'],
]);

const verdictWords = new Map([
  ['approve', 'Approved'],
  ['request_changes', 'Asked for changes'],
]);

const roleWords: Record<Role | 'cade', string> = {
  writer: 'Writer',
  reviewer: 'Reviewer',
  planner: 'Planner',
  checks: 'Checks',
  sweep: 'Night sweep',
  triage: 'Triage',
  cade: 'CADE',
};

const nightWords = new Map([
  ['done', 'went through as planned'],
  ['gate_closed', 'did not start, its gate was closed'],
  ['preflight_failed', 'did not start, the check before it failed'],
  ['no_sweep_skill', 'did not start, the repository has no sweep skill'],
  ['cap_reached', 'stopped at its limit'],
  ['window_ended', 'stopped when its window ended'],
  ['failed', 'failed'],
]);

const toolVerbs = new Map([
  ['Bash', 'Runs'],
  ['Read', 'Reads'],
  ['Edit', 'Changes'],
  ['MultiEdit', 'Changes'],
  ['NotebookEdit', 'Changes'],
  ['Write', 'Creates'],
  ['Grep', 'Searches'],
  ['Glob', 'Searches'],
  ['WebSearch', 'Searches'],
]);

const pastVerbs = new Map([
  ['Runs', 'Ran'],
  ['Reads', 'Read'],
  ['Changes', 'Changed'],
  ['Creates', 'Created'],
  ['Searches', 'Searched'],
  ['Uses', 'Used'],
]);

const dayMs = 86_400_000;

export const otherToolVerb = 'Uses';

export const stepWords = ['Queue', 'Agent', 'Checks', 'Review', 'Gate', 'Delivery'];

const runNames = new Map([
  ['implement', 'The agent writes'],
  ['fix', 'The agent fixes'],
  ['review', 'A second agent reviews'],
  ['plan', 'The planner plans the epic'],
  ['sweep', 'Looks for problems'],
  ['triage', 'Sorts what was found'],
]);

const laneWords = new Map([
  ['stage', 'Stage'],
  ['run', 'Run'],
  ['step', 'Step'],
  ['delivery', 'Delivery'],
  ['night', 'Night'],
]);

const stageNames = new Map([
  ['running', 'Agent'],
  ['verifying', 'Checks'],
  ['reviewing', 'Review'],
  ['fixing', 'Fix'],
  ['gated', 'Gate'],
]);

const runStepNames = new Map([
  ['CreateWorkspaceStep', 'Workspace'],
  ['RunAgentStep', 'Agent'],
  ['AnswerStep', 'Agent'],
  ['KeepDocumentStep', 'Document'],
  ['ScanCommitStep', 'Secret scan'],
  ['CommitChangesStep', 'Commit'],
  ['FinishCommittedStep', 'Finish'],
  ['FinishSweptStep', 'Finish'],
]);

const deliveryNames = new Map([
  ['push_branch', 'Push'],
  ['open_pull_request', 'Pull request'],
  ['add_labels', 'Labels'],
  ['remove_labels', 'Labels'],
  ['post_comment', 'Comment'],
  ['create_issue', 'Issue'],
  ['close_issue', 'Issue'],
]);

const barNames = new Map([
  ['stage', stageNames],
  ['run', runNames],
  ['step', runStepNames],
  ['delivery', deliveryNames],
  ['night', new Map([['night', 'Night']])],
]);

// The merge state is asked before the state, because a merge closes the issue, which moves the task on to closed.
export function stateWord(line: {
  state: string;
  waitsFor: string | null;
  mergeState: string | null;
  step: number;
  interrupted: boolean;
}): string {
  if (line.interrupted) {
    return 'Interrupted';
  }

  const left = line.state === 'delivered' || line.state === 'closed';
  if (left && line.mergeState === 'merged') {
    return 'Merged';
  }

  if (left && line.mergeState === 'closed') {
    return 'Closed without a merge';
  }

  switch (line.state) {
    case 'awaiting_decision':
      return line.waitsFor === 'split' ? 'Proposed a split' : 'Holds a change of the workflow';
    case 'delivered':
      return line.mergeState === 'open' ? 'Ready for your merge' : line.state;
    case 'closed':
      return 'Closed';
    case 'needs_human':
      return line.step === 2 ? 'The checks failed' : 'Stopped and needs you';
    default:
      return stateWords.get(line.state) ?? line.state;
  }
}

export function resultWord(run: RunLine): string {
  if (run.status === 'live') {
    return 'Works now';
  }

  if (run.status === 'interrupted') {
    return 'Interrupted';
  }

  if (run.asked) {
    return 'Asked you a question';
  }

  if (run.proposedSplit) {
    return 'Proposed a split';
  }

  const outcome = run.outcome ?? '';
  if (outcome === 'reviewed') {
    return verdictWords.get(run.verdict ?? '') ?? 'Finished';
  }

  return outcomeWords.get(outcome) ?? outcome;
}

export function resultReason(run: RunLine, stopped = false): string | null {
  if (run.status !== 'interrupted') {
    return run.reason;
  }

  return stopped ? 'You stopped it while it ran' : 'The worker stopped while it ran';
}

export function roleWord(role: Role | 'cade'): string {
  return roleWords[role];
}

export function runName(run: RunLine): string {
  return run.kind === null ? 'The checks run' : (runNames.get(run.kind) ?? run.kind);
}

export function laneWord(lane: string): string {
  return laneWords.get(lane) ?? lane;
}

export function barName(lane: string, word: string): string {
  return barNames.get(lane)?.get(word) ?? word;
}

// Minutes and seconds, as "4:51". The minutes go past 59.
export function clockWord(seconds: number): string {
  return `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, '0')}`;
}

export function durationWord(ms: number): string {
  const minutes = Math.max(1, Math.round(ms / 60_000));
  return minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)} h ${minutes % 60} min`;
}

export function timeWord(at: string): string {
  return new Date(at).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' });
}

export function momentWord(at: string): string {
  return new Date(at).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

// The days of the calendar of the browser from the day of a time to today. Today is 0.
export function daysAgo(at: string): number {
  return Math.round((new Date().setHours(0, 0, 0, 0) - new Date(at).setHours(0, 0, 0, 0)) / dayMs);
}

export function moneyWord(usd: number): string {
  return `$${usd.toFixed(2)}`;
}

export function countWord(count: number, one: string): string {
  return count === 1 ? `1 ${one}` : `${count} ${one}s`;
}

export function whereWords(repository: string, issue: number | null): string {
  return issue === null ? repository : `${repository}, issue #${issue}`;
}

export function waitWord(since: string): string {
  const minutes = Math.max(1, Math.floor((Date.now() - Date.parse(since)) / 60_000));
  if (minutes < 60) {
    return `${minutes} min`;
  }

  const hours = Math.floor(minutes / 60);
  return hours < 48 ? `${hours} h` : `${Math.floor(hours / 24)} days`;
}

export function nightWord(night: NightLine): string {
  if (night.outcome === null) {
    return night.interrupted ? 'Interrupted' : 'The night is running';
  }

  return nightWords.get(night.outcome) ?? night.outcome;
}

export function findingWord(finding: Finding): string {
  switch (finding.verdict) {
    case null:
      return 'Waits for the triage';
    case 'file':
      return finding.issue === null ? 'Waits for your decision' : `Filed as issue #${finding.issue}`;
    case 'reject':
      return 'Rejected by the triage';
    case 'duplicate':
      return finding.duplicateOf === null ? 'A duplicate' : `Already issue #${finding.duplicateOf}`;
    default:
      return finding.verdict;
  }
}

export function toolVerb(tool: string): string {
  return toolVerbs.get(tool) ?? otherToolVerb;
}

export function pastVerb(verb: string): string {
  return pastVerbs.get(verb) ?? verb;
}
